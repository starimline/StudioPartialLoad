using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.9.3 双端精准模型轮廓高亮引擎（Maker & Studio）：
    /// - 仅在悬停目标发生变化时触发一次（停留同槽位或未悬停时零每帧计算、零 GC、绝不掉帧）；
    /// - Maker 饰品槽位优先直接复用已加载的 SliderHighlight（同步其配色、Shader 与截图还原钩子，零 Harmony 补丁冲突）；
    /// - Studio（SliderHighlight 不在 Studio 进程加载）与服装部位（上衣/下装/鞋等）自动复用本地 KK_SliderHighlight.dll 内嵌的
    ///   bonelyfans.unity3d 着色器并读取 SliderHighlight.cfg 颜色配置（无文件时优雅降级为 Unity 内置半透明高亮材质）；
    /// - 严密保护：移开鼠标、关闭/折叠窗口、切页、F1 关开关、读卡/移除饰品/保存快照、以及截图（ScreenshotManager.OnPreCapture）
    ///   前均自动还原原材质，绝不污染卡片或截图。
    /// </summary>
    internal static class ContourHighlighter
    {
        internal const int TargetNone = 0;
        internal const int TargetAccessory = 1;
        internal const int TargetClothes = 2;

        private struct RestoreEntry
        {
            public Renderer Rend;
            public Material[] OrigMats;
        }

        private static ChaControl _activeCtrl;
        private static int _activeKind = TargetNone;
        private static int _activeIndex = -1;
        private static bool _usingExternalSliderHighlight;

        // 自身叠加高亮的还原列表与材质对象池（复用材质实例，避免悬停产生 GC 与显存泄漏）
        private static readonly List<RestoreEntry> _restoreList = new List<RestoreEntry>();
        private static readonly List<Material> _matPool = new List<Material>();

        // 延迟初始化的着色器与颜色
        private static bool _shaderAttempted;
        private static Shader _overlayShader;
        private static bool _shaderIsBonelyfans;
        private static Color _cachedStudioColor = new Color(0f, 1f, 0f, 1f);
        private static bool _colorLoaded;

        // SliderHighlight 反射缓存（仅 Maker 进程有值；零 Harmony 侵入）
        private static bool _shRefChecked;
        private static Type _shType;
        private static MethodInfo _shSetAccMethod;
        private static MethodInfo _shClearAccMethod;
        private static FieldInfo _shMatSolidField;
        private static FieldInfo _shColorField;

        // ScreenshotManager.OnPreCapture 钩子登记标记
        private static bool _screenshotHooked;
        private static Action _preCaptureHandler;

        internal static void Initialize()
        {
            if (_screenshotHooked) return;
            _screenshotHooked = true;
            try
            {
                Type smType = ReflectionUtil.FindLoadedType("Screencap.ScreenshotManager");
                if (smType == null)
                    smType = ReflectionUtil.FindLoadedType("BepInEx.ScreenshotManager.ScreenshotManager");
                if (smType != null)
                {
                    EventInfo ev = smType.GetEvent("OnPreCapture", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (ev != null && ev.EventHandlerType == typeof(Action))
                    {
                        _preCaptureHandler = new Action(Clear);
                        ev.AddEventHandler(null, _preCaptureHandler);
                        Plugin.Log.LogDebug("ContourHighlighter hooked ScreenshotManager.OnPreCapture.");
                    }
                }
            }
            catch { }
        }

        internal static void Shutdown()
        {
            Clear();
            try
            {
                if (_preCaptureHandler != null)
                {
                    Type smType = ReflectionUtil.FindLoadedType("Screencap.ScreenshotManager")
                        ?? ReflectionUtil.FindLoadedType("BepInEx.ScreenshotManager.ScreenshotManager");
                    if (smType != null)
                    {
                        EventInfo ev = smType.GetEvent("OnPreCapture", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                        if (ev != null) ev.RemoveEventHandler(null, _preCaptureHandler);
                    }
                    _preCaptureHandler = null;
                }
            }
            catch { }

            for (int i = 0; i < _matPool.Count; i++)
            {
                if (_matPool[i] != null) UnityEngine.Object.Destroy(_matPool[i]);
            }
            _matPool.Clear();
            _overlayShader = null;
            _shaderAttempted = false;
        }

        internal static void UpdateHover(ChaControl ctrl, int kind, int index)
        {
            bool enabled = Plugin.ShowContourHighlight != null && Plugin.ShowContourHighlight.Value;
            if (!enabled || ctrl == null || kind == TargetNone || index < 0)
            {
                if (_activeKind != TargetNone) Clear();
                return;
            }

            // 目标未变化 -> 零操作直接返回（0 GC / 0 帧率损耗）
            if (_activeCtrl == ctrl && _activeKind == kind && _activeIndex == index)
                return;

            Clear();

            _activeCtrl = ctrl;
            _activeKind = kind;
            _activeIndex = index;

            try
            {
                // Maker 饰品槽位优先复用 SliderHighlight 原生方法
                if (kind == TargetAccessory && ReflectionUtil.InMakerNow() && TryApplyViaSliderHighlight(index))
                {
                    _usingExternalSliderHighlight = true;
                    return;
                }

                GameObject targetObj = ResolveTargetObject(ctrl, kind, index);
                if (targetObj == null || !targetObj.activeInHierarchy)
                {
                    _activeCtrl = null;
                    _activeKind = TargetNone;
                    _activeIndex = -1;
                    return;
                }

                ApplyOwnContourHighlight(targetObj);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("ContourHighlighter.UpdateHover: " + e.Message);
                Clear();
            }
        }

        internal static void Clear()
        {
            if (_usingExternalSliderHighlight)
            {
                _usingExternalSliderHighlight = false;
                try
                {
                    if (_shClearAccMethod != null) _shClearAccMethod.Invoke(null, null);
                }
                catch { }
            }

            if (_restoreList.Count > 0)
            {
                for (int i = 0; i < _restoreList.Count; i++)
                {
                    RestoreEntry e = _restoreList[i];
                    try
                    {
                        if (e.Rend != null && e.OrigMats != null)
                            e.Rend.sharedMaterials = e.OrigMats;
                    }
                    catch { }
                }
                _restoreList.Clear();
            }

            _activeCtrl = null;
            _activeKind = TargetNone;
            _activeIndex = -1;
        }

        private static GameObject ResolveTargetObject(ChaControl ctrl, int kind, int index)
        {
            if (kind == TargetAccessory)
                return ReflectionUtil.GetAccessoryGameObject(ctrl, index);

            if (kind == TargetClothes && ctrl.objClothes != null && index >= 0 && index < ctrl.objClothes.Length)
                return ctrl.objClothes[index];

            return null;
        }

        // ------------------------------------------------------------ Maker SliderHighlight 反射复用

        private static void EnsureSliderHighlightReflection()
        {
            if (_shRefChecked) return;
            _shRefChecked = true;
            try
            {
                _shType = ReflectionUtil.FindLoadedType("SliderHighlight.SliderHighlightPlugin");
                if (_shType == null) return;
                _shSetAccMethod = _shType.GetMethod("SetAccessoryHighlight",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(int) }, null);
                _shClearAccMethod = _shType.GetMethod("ClearAccessoryHighlight",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                _shMatSolidField = _shType.GetField("_matSolid", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                _shColorField = _shType.GetField("_highlightColor", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch { }
        }

        private static bool TryApplyViaSliderHighlight(int slotId)
        {
            EnsureSliderHighlightReflection();
            if (_shSetAccMethod == null || _shClearAccMethod == null || _shMatSolidField == null)
                return false;
            try
            {
                Material matSolid = _shMatSolidField.GetValue(null) as Material;
                if (matSolid == null) return false;
                _shSetAccMethod.Invoke(null, new object[] { slotId });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static Color GetHighlightColor()
        {
            // 1) Maker 中若已加载 SliderHighlight，直接读取其实时 ConfigEntry<Color>
            EnsureSliderHighlightReflection();
            if (_shColorField != null)
            {
                try
                {
                    object cfg = _shColorField.GetValue(null);
                    if (cfg != null)
                    {
                        PropertyInfo valProp = cfg.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
                        if (valProp != null)
                        {
                            object v = valProp.GetValue(cfg, null);
                            if (v is Color) return (Color)v;
                        }
                    }
                }
                catch { }
            }

            // 2) Studio 中一次性读取 BepInEx\config\SliderHighlight.cfg 中的 [Maker Highlights] Color
            if (!_colorLoaded)
            {
                _colorLoaded = true;
                _cachedStudioColor = ReadColorFromSliderHighlightCfg();
            }
            return _cachedStudioColor;
        }

        private static Color ReadColorFromSliderHighlightCfg()
        {
            Color fallback = new Color(0f, 1f, 0f, 1f);
            try
            {
                string cfgPath = Path.Combine(Paths.ConfigPath, "SliderHighlight.cfg");
                if (!File.Exists(cfgPath)) return fallback;
                string[] lines = File.ReadAllLines(cfgPath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == '[') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    if (!string.Equals(key, "Color", StringComparison.OrdinalIgnoreCase)) continue;
                    string hex = line.Substring(eq + 1).Trim();
                    if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
                    Color parsed;
                    if (TryParseHexColor(hex, out parsed)) return parsed;
                }
            }
            catch { }
            return fallback;
        }

        private static bool TryParseHexColor(string hex, out Color col)
        {
            col = new Color(0f, 1f, 0f, 1f);
            if (string.IsNullOrEmpty(hex) || (hex.Length != 6 && hex.Length != 8)) return false;
            try
            {
                byte r = Convert.ToByte(hex.Substring(0, 2), 16);
                byte g = Convert.ToByte(hex.Substring(2, 2), 16);
                byte b = Convert.ToByte(hex.Substring(4, 2), 16);
                byte a = hex.Length == 8 ? Convert.ToByte(hex.Substring(6, 2), 16) : (byte)255;
                col = new Color(r / 255f, g / 255f, b / 255f, a / 255f);
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ 着色器获取（复用 bonelyfans.unity3d + 内置降级）

        private static Shader EnsureOverlayShader()
        {
            if (_overlayShader != null) return _overlayShader;
            if (_shaderAttempted) return null;
            _shaderAttempted = true;

            // 1) 若 Maker 已加载 SliderHighlight，直接借用其 _matSolid.shader
            EnsureSliderHighlightReflection();
            if (_shMatSolidField != null)
            {
                try
                {
                    Material m = _shMatSolidField.GetValue(null) as Material;
                    if (m != null && m.shader != null)
                    {
                        _overlayShader = m.shader;
                        _shaderIsBonelyfans = true;
                        return _overlayShader;
                    }
                }
                catch { }
            }

            // 2) Studio：通过 ReflectionOnlyLoadFrom 只读读取本地 KK_SliderHighlight.dll 的内嵌资源（不触发插件加载/静态构造）
            try
            {
                string shDll = FindSliderHighlightDllPath();
                if (!string.IsNullOrEmpty(shDll) && File.Exists(shDll))
                {
                    Assembly refAsm = Assembly.ReflectionOnlyLoadFrom(shDll);
                    if (refAsm != null)
                    {
                        using (Stream st = refAsm.GetManifestResourceStream("SliderHighlight.bonelyfans.unity3d"))
                        {
                            if (st != null && st.Length > 0)
                            {
                                byte[] bytes = new byte[st.Length];
                                int read = 0;
                                while (read < bytes.Length)
                                {
                                    int n = st.Read(bytes, read, bytes.Length - read);
                                    if (n <= 0) break;
                                    read += n;
                                }
                                AssetBundle ab = AssetBundle.LoadFromMemory(bytes);
                                if (ab != null)
                                {
                                    try
                                    {
                                        string[] names = ab.GetAllAssetNames();
                                        for (int i = 0; i < names.Length; i++)
                                        {
                                            if (names[i].EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
                                            {
                                                _overlayShader = ab.LoadAsset<Shader>(names[i]);
                                                if (_overlayShader != null)
                                                {
                                                    _shaderIsBonelyfans = true;
                                                    break;
                                                }
                                            }
                                        }
                                        if (_overlayShader == null)
                                        {
                                            Shader[] all = ab.LoadAllAssets<Shader>();
                                            if (all != null && all.Length > 0 && all[0] != null)
                                            {
                                                _overlayShader = all[0];
                                                _shaderIsBonelyfans = true;
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        ab.Unload(false);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("ContourHighlighter bonelyfans shader load skipped: " + e.Message);
            }

            // 3) 兜底降级：使用 Unity 5.6 内置透明染色着色器
            if (_overlayShader == null)
            {
                _overlayShader = Shader.Find("Hidden/Internal-Colored")
                    ?? Shader.Find("Sprites/Default")
                    ?? Shader.Find("Unlit/Transparent");
                _shaderIsBonelyfans = false;
            }

            return _overlayShader;
        }

        private static string FindSliderHighlightDllPath()
        {
            try
            {
                string direct = Path.Combine(Paths.PluginPath, GameCompat.SliderHighlightDllName);
                if (File.Exists(direct)) return direct;
                string[] found = Directory.GetFiles(Paths.PluginPath, GameCompat.SliderHighlightDllName, SearchOption.AllDirectories);
                if (found != null && found.Length > 0) return found[0];
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------ 可逆叠加材质应用（对象池复用）

        private static Material GetPooledMaterial(int poolIdx, Shader shader, Color col, Material refOrig)
        {
            while (_matPool.Count <= poolIdx)
            {
                Material m = new Material(shader);
                m.name = "SPL_ContourHighlight";
                m.hideFlags = HideFlags.HideAndDontSave;
                _matPool.Add(m);
            }

            Material mat = _matPool[poolIdx];
            if (mat == null || mat.shader != shader)
            {
                if (mat != null) UnityEngine.Object.Destroy(mat);
                mat = new Material(shader);
                mat.name = "SPL_ContourHighlight";
                mat.hideFlags = HideFlags.HideAndDontSave;
                _matPool[poolIdx] = mat;
            }

            if (_shaderIsBonelyfans)
            {
                mat.SetInt("_UseMaterialColor", 1);
                mat.SetColor("_Color", col);
                Texture alphaMask = (refOrig != null && refOrig.HasProperty("_AlphaMask")) ? refOrig.GetTexture("_AlphaMask") : null;
                Texture mainTex = (refOrig != null && refOrig.HasProperty("_MainTex")) ? refOrig.GetTexture("_MainTex") : null;
                mat.SetTexture("_AlphaMask", alphaMask);
                mat.SetTexture("_MainTex", mainTex);
            }
            else
            {
                Color translucent = new Color(col.r, col.g, col.b, Mathf.Clamp(col.a * 0.42f, 0.2f, 0.55f));
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", translucent);
                if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
            }

            return mat;
        }

        private static void ApplyOwnContourHighlight(GameObject targetObj)
        {
            Shader shader = EnsureOverlayShader();
            if (shader == null) return;

            Renderer[] rends = targetObj.GetComponentsInChildren<Renderer>(false);
            if (rends == null || rends.Length == 0) return;

            Color col = GetHighlightColor();
            int poolIdx = 0;

            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                Material[] orig = r.sharedMaterials;
                if (orig == null || orig.Length == 0) continue;

                // 防止重复叠加
                bool alreadyTagged = false;
                for (int m = 0; m < orig.Length; m++)
                {
                    if (orig[m] != null && orig[m].name == "SPL_ContourHighlight")
                    {
                        alreadyTagged = true;
                        break;
                    }
                }
                if (alreadyTagged) continue;

                Material overlay = GetPooledMaterial(poolIdx++, shader, col, orig[0]);
                Material[] next = new Material[orig.Length + 1];
                for (int m = 0; m < orig.Length; m++) next[m] = orig[m];
                next[orig.Length] = overlay;

                RestoreEntry entry;
                entry.Rend = r;
                entry.OrigMats = orig;
                _restoreList.Add(entry);
                r.sharedMaterials = next;
            }
        }
    }
}
