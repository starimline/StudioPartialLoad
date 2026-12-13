using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using ExtensibleSaveFormat;
using Studio;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.9.1 内置文件拖拽读取引擎（零冲突自动退让，无 F1 开关）：
    /// - Start() 初始化时通过 Chainloader.PluginInfos 自动检测外部 DragAndDrop 插件：
    ///   - 已安装外部 DragAndDrop 时：静默跳过内置 WM_DROPFILES 钩子且不拦截外部 OnFiles，完全交由外部插件处理拖拽，
    ///     本插件底层读卡钩子无缝响应并按勾选执行部分过滤；
    ///   - 未安装外部 DragAndDrop 时：自动启用原生 Win32 WH_GETMESSAGE + DragAcceptFiles + WM_DROPFILES 钩子；
    /// - 全链路 try-catch 保护，异常仅写 Debug 日志并安全降级，绝不抛出红字报错。
    /// </summary>
    internal static class DragDropManager
    {
        internal enum CardKind
        {
            Unknown = 0,
            Character = 1,
            Coordinate = 2,
            Scene = 3,
            Pose = 4
        }

        private sealed class DropBatch
        {
            public readonly List<string> Files;
            public readonly bool ShiftHeld;

            public DropBatch(List<string> files, bool shiftHeld)
            {
                Files = files;
                ShiftHeld = shiftHeld;
            }
        }

        // ------------------------------------------------------------ Win32 P/Invoke

        private const int WH_GETMESSAGE = 3;
        private const uint WM_DROPFILES = 0x0233;
        private const uint PM_REMOVE = 0x0001;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public POINT pt;
        }

        private delegate bool EnumThreadDelegate(IntPtr hwnd, IntPtr lParam);
        private delegate IntPtr HookProc(int code, IntPtr wParam, ref MSG lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint dwThreadId, EnumThreadDelegate lpfn, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, ref MSG lParam);

        [DllImport("shell32.dll")]
        private static extern void DragAcceptFiles(IntPtr hWnd, bool fAccept);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint DragQueryFile(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);

        [DllImport("shell32.dll")]
        private static extern void DragFinish(IntPtr hDrop);

        // ------------------------------------------------------------ 状态与队列

        private static readonly object QueueLock = new object();
        private static readonly Queue<DropBatch> Pending = new Queue<DropBatch>();

        private static bool _initialized;
        private static bool _externalPresent;
        private static IntPtr _mainHwnd = IntPtr.Zero;
        private static IntPtr _hookHandle = IntPtr.Zero;
        // 必须长期持有托管委托引用，防止 GC 回收引发非托管回调崩溃
        private static HookProc _pinnedHookProc;

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] KStudioBytes = Encoding.UTF8.GetBytes("【KStudio】");

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                _externalPresent = DetectExternalDragAndDrop();
                if (_externalPresent)
                {
                    Plugin.Log.LogInfo("DragDrop: external DragAndDrop plugin detected via Chainloader; built-in WM_DROPFILES hook yielded cleanly.");
                    return;
                }
                InstallNativeHook();
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("DragDropManager init degraded safely: " + e.Message);
            }
        }

        internal static void Shutdown()
        {
            try
            {
                if (_hookHandle != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookHandle);
                    _hookHandle = IntPtr.Zero;
                }
                if (_mainHwnd != IntPtr.Zero)
                {
                    try { DragAcceptFiles(_mainHwnd, false); } catch { }
                    _mainHwnd = IntPtr.Zero;
                }
                _pinnedHookProc = null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("DragDropManager shutdown: " + e.Message);
            }
        }

        private static bool DetectExternalDragAndDrop()
        {
            try
            {
                if (Chainloader.PluginInfos != null)
                {
                    if (Chainloader.PluginInfos.ContainsKey("keelhauled.draganddrop"))
                        return true;
                    foreach (KeyValuePair<string, PluginInfo> kv in Chainloader.PluginInfos)
                    {
                        string guid = kv.Key ?? "";
                        string name = (kv.Value != null && kv.Value.Metadata != null) ? (kv.Value.Metadata.Name ?? "") : "";
                        if (guid.IndexOf("draganddrop", StringComparison.OrdinalIgnoreCase) >= 0
                            || name.IndexOf("draganddrop", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("DetectExternalDragAndDrop Chainloader check: " + e.Message);
            }

            try
            {
                if (ReflectionUtil.FindAssembly("DragAndDrop.Koikatu") != null
                    || ReflectionUtil.FindAssemblyContaining("DragAndDrop") != null)
                {
                    return true;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("DetectExternalDragAndDrop assembly check: " + e.Message);
            }
            return false;
        }

        private static void InstallNativeHook()
        {
            try
            {
                uint threadId = GetCurrentThreadId();
                _mainHwnd = FindUnityMainWindow(threadId);
                if (_mainHwnd == IntPtr.Zero)
                {
                    Plugin.Log.LogDebug("DragDrop: UnityWndClass main window not ready yet; native hook deferred.");
                    return;
                }

                _pinnedHookProc = new HookProc(NativeHookCallback);
                IntPtr hMod = GetModuleHandle(null);
                _hookHandle = SetWindowsHookEx(WH_GETMESSAGE, _pinnedHookProc, hMod, threadId);
                if (_hookHandle == IntPtr.Zero)
                {
                    Plugin.Log.LogDebug("DragDrop: SetWindowsHookEx failed (err=" + Marshal.GetLastWin32Error() + "); degraded safely.");
                    return;
                }

                DragAcceptFiles(_mainHwnd, true);
                Plugin.Log.LogInfo("DragDrop: standalone native Win32 WM_DROPFILES hook installed (hwnd=0x" + _mainHwnd.ToString("X") + ").");
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("DragDrop InstallNativeHook degraded safely: " + e.Message);
            }
        }

        private static IntPtr FindUnityMainWindow(uint threadId)
        {
            IntPtr unityHwnd = IntPtr.Zero;
            IntPtr fallbackHwnd = IntPtr.Zero;
            StringBuilder sb = new StringBuilder(128);
            EnumThreadWindows(threadId, delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hwnd)) return true;
                sb.Length = 0;
                if (GetClassName(hwnd, sb, sb.Capacity) > 0)
                {
                    string cls = sb.ToString();
                    if (string.Equals(cls, "UnityWndClass", StringComparison.OrdinalIgnoreCase))
                    {
                        unityHwnd = hwnd;
                        return false;
                    }
                }
                if (fallbackHwnd == IntPtr.Zero) fallbackHwnd = hwnd;
                return true;
            }, IntPtr.Zero);
            return unityHwnd != IntPtr.Zero ? unityHwnd : fallbackHwnd;
        }

        private static IntPtr NativeHookCallback(int code, IntPtr wParam, ref MSG msg)
        {
            if (code >= 0
                && !_externalPresent
                && ((uint)wParam.ToInt64() & PM_REMOVE) != 0
                && msg.message == WM_DROPFILES)
            {
                try
                {
                    IntPtr hDrop = msg.wParam;
                    uint count = DragQueryFile(hDrop, 0xFFFFFFFFu, null, 0);
                    List<string> files = new List<string>((int)count);
                    StringBuilder buf = new StringBuilder(1024);
                    for (uint i = 0; i < count; i++)
                    {
                        uint need = DragQueryFile(hDrop, i, null, 0);
                        if (need == 0) continue;
                        if (buf.Capacity < (int)need + 2) buf.Capacity = (int)need + 2;
                        buf.Length = 0;
                        if (DragQueryFile(hDrop, i, buf, (uint)buf.Capacity) > 0)
                            files.Add(buf.ToString());
                    }
                    DragFinish(hDrop);
                    if (files.Count > 0)
                    {
                        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                        EnqueueFiles(files, shift);
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("DragDrop NativeHookCallback: " + e.Message);
                }
            }
            return CallNextHookEx(_hookHandle, code, wParam, ref msg);
        }

        private static void EnqueueFiles(List<string> files, bool shiftHeld)
        {
            lock (QueueLock)
            {
                Pending.Enqueue(new DropBatch(files, shiftHeld));
            }
        }

        // ------------------------------------------------------------ 主线程消费

        private static int _retryHookTicks;

        internal static void Tick()
        {
            if (!_initialized || _externalPresent) return;

            // 如果 Start 阶段窗口尚未创建，在主线程延迟补装一次原生钩子（仅无外部 DragAndDrop 时）
            if (_hookHandle == IntPtr.Zero && _retryHookTicks < 300)
            {
                _retryHookTicks++;
                if (_retryHookTicks % 60 == 0)
                {
                    try { InstallNativeHook(); } catch { }
                }
            }

            DropBatch batch = null;
            lock (QueueLock)
            {
                if (Pending.Count > 0) batch = Pending.Dequeue();
            }
            if (batch == null) return;

            try
            {
                ProcessBatch(batch);
            }
            catch (Exception e)
            {
                Loader.StatusMessage = "拖拽读取异常: " + e.Message;
                Plugin.Log.LogError("DragDrop ProcessBatch failed: " + e);
            }
        }

        private static void ProcessBatch(DropBatch batch)
        {
            if (batch == null || batch.Files == null || batch.Files.Count == 0) return;

            bool inStudio = ReflectionUtil.InStudioNow();
            bool inMaker = !inStudio && ReflectionUtil.InMakerNow();
            if (!inStudio && !inMaker) return;

            List<string> charas = new List<string>();
            List<string> coords = new List<string>();
            List<string> scenes = new List<string>();
            List<string> poses = new List<string>();
            int ignored = 0;

            for (int i = 0; i < batch.Files.Count; i++)
            {
                string path = batch.Files[i];
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                CardKind kind = IdentifyCard(path);
                if (kind == CardKind.Character) charas.Add(path);
                else if (kind == CardKind.Coordinate) coords.Add(path);
                else if (kind == CardKind.Scene) scenes.Add(path);
                else if (kind == CardKind.Pose) poses.Add(path);
                else ignored++;
            }

            if (charas.Count == 0 && coords.Count == 0 && scenes.Count == 0 && poses.Count == 0)
            {
                if (ignored > 0) Loader.StatusMessage = "拖入的文件不是有效的 KK 卡片（已忽略）。";
                return;
            }

            if (inStudio)
            {
                if (scenes.Count > 0) DispatchStudioScenes(scenes, batch.ShiftHeld);
                if (charas.Count > 0) DispatchStudioCharacters(charas);
                if (coords.Count > 0) DispatchStudioCoordinates(coords);
                if (poses.Count > 0) DispatchStudioPoses(poses);
            }
            else if (inMaker)
            {
                if (charas.Count > 0) DispatchMakerCharacter(charas[0]);
                if (coords.Count > 0) DispatchMakerCoordinate(coords[0]);
                if (scenes.Count > 0 || poses.Count > 0)
                    Loader.StatusMessage = "Maker 模式不支持场景卡/姿势卡。";
            }

            PartialLoadWindow.InvalidateSlotCache();
        }

        // ------------------------------------------------------------ Studio 分发

        private static List<OCIChar> GetSelectedStudioChars()
        {
            List<OCIChar> list = new List<OCIChar>();
            try
            {
                GuideObjectManager gom = Singleton<GuideObjectManager>.Instance;
                if (gom == null || gom.selectObjectKey == null) return list;
                int[] keys = gom.selectObjectKey;
                for (int i = 0; i < keys.Length; i++)
                {
                    OCIChar ch = Studio.Studio.GetCtrlInfo(keys[i]) as OCIChar;
                    if (ch != null && !list.Contains(ch)) list.Add(ch);
                }
            }
            catch { }
            return list;
        }

        private static void DispatchStudioCharacters(List<string> paths)
        {
            List<OCIChar> selected = GetSelectedStudioChars();
            if (selected.Count > 0)
            {
                if (paths.Count == 1)
                {
                    for (int i = 0; i < selected.Count; i++)
                        LoadSingleStudioChar(selected[i], paths[0]);
                }
                else
                {
                    int n = Math.Min(selected.Count, paths.Count);
                    for (int i = 0; i < n; i++)
                        LoadSingleStudioChar(selected[i], paths[i]);
                }
                UpdateStudioStateInfo();
            }
            else
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    byte sex = PeekCharacterSex(paths[i]);
                    if (sex == 0) Studio.Studio.Instance.AddMale(paths[i]);
                    else Studio.Studio.Instance.AddFemale(paths[i]);
                    Loader.StatusMessage = "已新建人物卡: " + Path.GetFileName(paths[i]);
                }
            }
        }

        private static void LoadSingleStudioChar(OCIChar ch, string path)
        {
            if (ch == null || ch.charInfo == null) return;
            // 直接调用原生 OCIChar.ChangeChara：当本插件 Enabled=true 时自动进入 HandleCharacter 部分读取；关闭时原生完整读取
            ch.ChangeChara(path);
        }

        private static void DispatchStudioCoordinates(List<string> paths)
        {
            List<OCIChar> selected = GetSelectedStudioChars();
            if (selected.Count == 0)
            {
                Loader.StatusMessage = "请先在 Studio 选中角色后再拖入服装卡。";
                return;
            }
            if (paths.Count == 1)
            {
                for (int i = 0; i < selected.Count; i++)
                    selected[i].LoadClothesFile(paths[0]);
            }
            else
            {
                int n = Math.Min(selected.Count, paths.Count);
                for (int i = 0; i < n; i++)
                    selected[i].LoadClothesFile(paths[i]);
            }
            UpdateStudioStateInfo();
        }

        private static void UpdateStudioStateInfo()
        {
            try
            {
                Studio.MPCharCtrl mp = UnityEngine.Object.FindObjectOfType<Studio.MPCharCtrl>();
                if (mp == null) return;
                object selObj = ReflectionUtil.GetMember(mp, "select", true);
                if (selObj != null)
                {
                    int sel = Convert.ToInt32(selObj);
                    mp.OnClickRoot(sel);
                }
            }
            catch { }
        }

        private static void DispatchStudioPoses(List<string> paths)
        {
            List<OCIChar> selected = GetSelectedStudioChars();
            if (selected.Count == 0)
            {
                Loader.StatusMessage = "请先在 Studio 选中角色后再拖入姿势卡。";
                return;
            }
            string posePath = paths[0];
            for (int i = 0; i < selected.Count; i++)
            {
                try { PauseCtrl.Load(selected[i], posePath); }
                catch (Exception e) { Plugin.Log.LogWarning("DragDrop pose load failed: " + e.Message); }
            }
            Loader.StatusMessage = "已载入姿势卡: " + Path.GetFileName(posePath);
        }

        private static void DispatchStudioScenes(List<string> paths, bool shiftHeld)
        {
            Studio.Studio studio = Studio.Studio.Instance;
            if (studio == null) return;

            if (shiftHeld)
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    studio.ImportScene(paths[i]);
                    Loader.StatusMessage = "已导入场景卡: " + Path.GetFileName(paths[i]);
                }
                return;
            }

            string scenePath = paths[0];
            try { if (studio.colorPalette != null) studio.colorPalette.visible = false; } catch { }

            bool hasObjects = studio.dicObjectCtrl != null && studio.dicObjectCtrl.Count > 0;
            if (hasObjects)
            {
                try
                {
                    Studio.CheckScene.unityActionYes = delegate
                    {
                        Manager.Scene.Instance.UnLoad();
                        studio.StartCoroutine(studio.LoadSceneCoroutine(scenePath));
                        Loader.StatusMessage = "已加载场景卡: " + Path.GetFileName(scenePath);
                    };
                    Studio.CheckScene.unityActionNo = delegate
                    {
                        Manager.Scene.Instance.UnLoad();
                    };
                    if (studio.systemButtonCtrl != null)
                    {
                        Sprite sp = ReflectionUtil.GetMember(studio.systemButtonCtrl, "spriteInit", true) as Sprite;
                        if (sp != null) Studio.CheckScene.sprite = sp;
                    }
                    Manager.Scene.Instance.LoadReserve(new Manager.Scene.Data
                    {
                        levelName = "StudioCheck",
                        isAdd = true
                    }, false);
                    return;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("DragDrop CheckScene fallback to direct load: " + e.Message);
                }
            }

            studio.StartCoroutine(studio.LoadSceneCoroutine(scenePath));
            Loader.StatusMessage = "已加载场景卡: " + Path.GetFileName(scenePath);
        }

        // ------------------------------------------------------------ Maker 分发

        private static void DispatchMakerCharacter(string path)
        {
            ChaControl ctrl = ReflectionUtil.MakerChaCtrl();
            if (ctrl == null || ctrl.chaFile == null) return;

            byte origSex = ctrl.sex;
            // 统一经由原生 LoadFileLimited：
            // - 关闭或全选 17 项时零开销直通原生（完整触发 KKAPI ChaFileControl_LoadLimitedPostHook）；
            // - 部分勾选时 MakerLimitedBefore 自动复用 Studio 合成引擎写出 filteredPath 再经 LoadFileLimited 单次载入；
            // 注意：Illusion 原版 LoadFileLimited 即使成功也固定返回 false，必须以 GetLastErrorCode() == 0 判成败！
            ctrl.chaFile.LoadFileLimited(path, origSex, true, true, true, true, true);
            if (Plugin.Enabled.Value && !Plugin.AnyCharacterSelected()) return;
            if (ctrl.chaFile.GetLastErrorCode() != 0)
            {
                Loader.StatusMessage = "人物卡读取失败: " + Path.GetFileName(path);
                return;
            }
            if (ctrl.chaFile.parameter != null && ctrl.chaFile.parameter.sex != origSex)
                ctrl.chaFile.parameter.sex = origSex;
            ctrl.ChangeCoordinateType(true);
            ctrl.Reload(false, false, false, false);
            if (!Plugin.Enabled.Value)
                Loader.StatusMessage = "已完整读取人物卡: " + Path.GetFileName(path);

            ChaCustom.CustomBase cb = Singleton<ChaCustom.CustomBase>.Instance;
            if (cb != null) cb.updateCustomUI = true;
        }

        private static void DispatchMakerCoordinate(string path)
        {
            ChaControl ctrl = ReflectionUtil.MakerChaCtrl();
            if (ctrl == null || ctrl.nowCoordinate == null) return;

            bool ok = ctrl.nowCoordinate.LoadFile(path);
            if (!ok)
            {
                if (Plugin.Enabled.Value && !Plugin.AnyCoordinateSelected()) return;
                Loader.StatusMessage = "服装卡读取失败: " + Path.GetFileName(path);
                return;
            }

            ctrl.Reload(false, true, true, true);
            ctrl.AssignCoordinate((ChaFileDefine.CoordinateType)ctrl.fileStatus.coordinateType);

            ChaCustom.CustomBase cb = Singleton<ChaCustom.CustomBase>.Instance;
            if (cb != null) cb.updateCustomUI = true;

            Loader.StatusMessage = "已读取服装卡: " + Path.GetFileName(path);
        }

        // ------------------------------------------------------------ 流式卡片头校验（0 整文件拷贝）

        internal static CardKind IdentifyCard(string path)
        {
            try
            {
                string ext = Path.GetExtension(path);
                if (string.IsNullOrEmpty(ext)) return CardKind.Unknown;
                bool isPng = string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase);
                bool isDat = string.Equals(ext, ".dat", StringComparison.OrdinalIgnoreCase);
                if (!isPng && !isDat) return CardKind.Unknown;

                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (isDat)
                    {
                        byte[] head = new byte[Math.Min(64, (int)fs.Length)];
                        int rd = fs.Read(head, 0, head.Length);
                        string s0 = TryRead7BitString(head, 0, rd);
                        return s0 == "【pose】" ? CardKind.Pose : CardKind.Unknown;
                    }

                    long postIend = FindPngPostIendOffset(fs);
                    if (postIend < 0 || postIend >= fs.Length) return CardKind.Unknown;

                    fs.Position = postIend;
                    int sampleLen = (int)Math.Min(256, fs.Length - postIend);
                    byte[] sample = new byte[sampleLen];
                    int read = fs.Read(sample, 0, sampleLen);
                    if (read < 6) return CardKind.Unknown;

                    // 1) 姿势卡：IEND 后直接是 7-bit 字符串 "【pose】"
                    string directStr = TryRead7BitString(sample, 0, read);
                    if (directStr == "【pose】") return CardKind.Pose;

                    // 2) 人物卡 / 服装卡：IEND 后 4 字节 int32 productNo + 7-bit 标记串
                    if (read > 8)
                    {
                        string marker = TryRead7BitString(sample, 4, read);
                        if (!string.IsNullOrEmpty(marker))
                        {
                            if (marker.StartsWith("【KoiKatuChara", StringComparison.Ordinal))
                                return CardKind.Character;
                            if (marker == "【KoiKatuClothes】")
                                return CardKind.Coordinate;
                        }
                    }

                    // 3) Studio 场景卡极速判定：IEND 后紧跟版本串（如 "1.0.4.2"）+ 合法对象计数
                    if (LooksLikeSceneHeader(sample, read, directStr))
                        return CardKind.Scene;

                    // 4) 兜底：流式扫描后半段是否含 "【KStudio】"（限小文件/异形头）
                    if (fs.Length - postIend <= 16 * 1024 * 1024 && StreamContainsBytes(fs, postIend, KStudioBytes))
                        return CardKind.Scene;
                }
            }
            catch { }
            return CardKind.Unknown;
        }

        private static long FindPngPostIendOffset(FileStream fs)
        {
            if (fs.Length < 33) return -1;
            byte[] sig = new byte[8];
            if (fs.Read(sig, 0, 8) != 8) return -1;
            for (int i = 0; i < 8; i++) if (sig[i] != PngSignature[i]) return -1;

            byte[] hdr = new byte[8];
            while (fs.Position + 12 <= fs.Length)
            {
                if (fs.Read(hdr, 0, 8) != 8) return -1;
                uint chunkLen = ((uint)hdr[0] << 24) | ((uint)hdr[1] << 16) | ((uint)hdr[2] << 8) | hdr[3];
                bool isIend = hdr[4] == (byte)'I' && hdr[5] == (byte)'E' && hdr[6] == (byte)'N' && hdr[7] == (byte)'D';
                long next = fs.Position + (long)chunkLen + 4L;
                if (next > fs.Length || next < fs.Position) return -1;
                fs.Position = next;
                if (isIend) return fs.Position;
            }
            return -1;
        }

        private static string TryRead7BitString(byte[] buf, int offset, int limit)
        {
            if (buf == null || offset < 0 || offset >= limit) return null;
            int len = 0;
            int shift = 0;
            int pos = offset;
            while (pos < limit && shift < 28)
            {
                byte b = buf[pos++];
                len |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }
            if (len <= 0 || len > 128 || pos + len > limit) return null;
            try { return Encoding.UTF8.GetString(buf, pos, len); }
            catch { return null; }
        }

        private static bool LooksLikeSceneHeader(byte[] sample, int read, string verStr)
        {
            if (string.IsNullOrEmpty(verStr) || verStr.Length < 5 || verStr.Length > 16) return false;
            int dots = 0;
            for (int i = 0; i < verStr.Length; i++)
            {
                char ch = verStr[i];
                if (ch == '.') dots++;
                else if (ch < '0' || ch > '9') return false;
            }
            if (dots < 2 || dots > 3) return false;
            int afterVer = 1 + Encoding.UTF8.GetByteCount(verStr);
            if (afterVer + 4 > read) return false;
            int objCount = BitConverter.ToInt32(sample, afterVer);
            return objCount >= 0 && objCount < 2000000;
        }

        private static bool StreamContainsBytes(FileStream fs, long startOffset, byte[] needle)
        {
            if (needle == null || needle.Length == 0) return false;
            fs.Position = startOffset;
            byte[] buf = new byte[65536];
            int overlap = needle.Length - 1;
            int carry = 0;
            int n;
            while ((n = fs.Read(buf, carry, buf.Length - carry)) > 0)
            {
                int total = carry + n;
                int limit = total - needle.Length;
                for (int i = 0; i <= limit; i++)
                {
                    if (buf[i] != needle[0]) continue;
                    bool match = true;
                    for (int j = 1; j < needle.Length; j++)
                    {
                        if (buf[i + j] != needle[j]) { match = false; break; }
                    }
                    if (match) return true;
                }
                if (total >= overlap)
                {
                    Array.Copy(buf, total - overlap, buf, 0, overlap);
                    carry = overlap;
                }
                else carry = total;
            }
            return false;
        }

        private static readonly byte[] SexToken = { 0xA3, (byte)'s', (byte)'e', (byte)'x' };

        /// <summary>
        /// 纯字节流读取人物卡性别（绝不实例化 ChaFileControl 或改动 ExtendedSave.LoadEventsEnabled），
        /// 彻底避免在 Studio.AddFemale 前触发第三方 LoadCharaFile 钩子导致 KKS 卡 Pushup/ABMX/套装状态异常。
        /// </summary>
        private static byte PeekCharacterSex(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long postIend = FindPngPostIendOffset(fs);
                    if (postIend < 0 || postIend >= fs.Length) return 1;

                    fs.Position = postIend;
                    byte[] buf = new byte[65536];
                    int carry = 0;
                    int tokenLen = SexToken.Length;
                    int overlap = tokenLen; // 留出 tokenLen 字节以保证跨块时能读到紧随其后的 sex 字节
                    int n;
                    while ((n = fs.Read(buf, carry, buf.Length - carry)) > 0)
                    {
                        int total = carry + n;
                        int limit = total - tokenLen - 1;
                        for (int i = 0; i <= limit; i++)
                        {
                            if (buf[i] == SexToken[0]
                                && buf[i + 1] == SexToken[1]
                                && buf[i + 2] == SexToken[2]
                                && buf[i + 3] == SexToken[3])
                            {
                                byte v = buf[i + 4];
                                if (v == 0 || v == 1) return v;
                            }
                        }
                        if (total >= overlap)
                        {
                            Array.Copy(buf, total - overlap, buf, 0, overlap);
                            carry = overlap;
                        }
                        else carry = total;
                    }
                }
            }
            catch { }
            return 1; // 默认女性
        }
    }
}
