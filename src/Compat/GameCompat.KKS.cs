using System;
using System.Reflection;
using HarmonyLib;
using Studio;

namespace StudioPartialLoad
{
    /// <summary>
    /// Koikatsu Sunshine (KKS, Unity 2019.4.9f1 / .NET 4.x + HF Patch) 独立平台适配层。
    /// 仅在编译 KKS 目标时参与编译，与 KK 平台代码物理隔离。
    /// </summary>
    internal static class GameCompat
    {
        internal const string AssemblyDescriptionText =
            "Fine-grained partial card loader and built-in drag-and-drop for Koikatsu Sunshine (Maker & CharaStudio).";

        internal const string CoordLoadOptionGuid = "com.jim60105.kks.coordinateloadoption";
        internal const string PushupAssemblyName = "KKS_Pushup";
        internal const string SliderHighlightDllName = "KKS_SliderHighlight.dll";
        internal const int DefaultCoordCount = 4;

        // 完整覆盖 HF Patch KKS_MaterialEditor v5.0 全部 11 项材质/属性列表
        internal static readonly string[] MeListKeys =
        {
            "RendererPropertyList",
            "MaterialNamePropertyList",
            "MaterialFloatPropertyList",
            "MaterialKeywordPropertyList",
            "MaterialColorPropertyList",
            "MaterialVectorPropertyList",
            "MaterialTexturePropertyList",
            "MaterialCubemapPropertyList",
            "MaterialShaderList",
            "MaterialCopyList",
            "ProjectorPropertyList"
        };

        internal static bool IsMeShaderParamList(string key)
        {
            return key == "MaterialShaderList"
                || key == "MaterialFloatPropertyList"
                || key == "MaterialColorPropertyList"
                || key == "MaterialVectorPropertyList"
                || key == "MaterialKeywordPropertyList"
                || key == "MaterialTexturePropertyList"
                || key == "MaterialCubemapPropertyList";
        }

        /// <summary>优先按 KKS 原生格式读取人物卡，失败时自动回退 LoadCharaFileKoikatsu 兼容读取旧 KK 人物卡。</summary>
        internal static bool LoadSourceCharaCard(ChaFileControl src, string path)
        {
            if (src == null) return false;
            if (src.LoadCharaFile(path, 255, true, true)) return true;
            return src.LoadCharaFileKoikatsu(path, 255, true, true);
        }

        internal static void CopyExtraCharaInfo(ChaFileControl dst, ChaFileControl src)
        {
            if (dst != null && src != null && src.about != null)
                dst.about = src.about;
        }

        internal static void CallLoadFileLimitedAll(ChaFileControl target, string path, byte sex)
        {
            target.LoadFileLimited(path, sex, true, true, true, true, true, true);
        }

        internal static void PatchMakerPlatform(Harmony harmony)
        {
            try
            {
                MethodInfo limited = typeof(ChaFileControl).GetMethod("LoadFileLimited",
                    new Type[] { typeof(string), typeof(byte), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                if (limited != null)
                {
                    harmony.Patch(limited,
                        new HarmonyMethod(typeof(GameCompat).GetMethod("MakerLimitedBeforeKKS", BindingFlags.Static | BindingFlags.NonPublic)),
                        null, null, null, null);
                    Plugin.Log.LogInfo("maker patch ok: LoadFileLimited (KKS 8-arg unified takeover)");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("maker patch LoadFileLimited (KKS) failed: " + e.Message); }

            try
            {
                MethodInfo extToggle = typeof(ChaCustom.CustomFileWindow).GetMethod("get_tglChaLoadExtension",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (extToggle != null)
                {
                    harmony.Patch(extToggle,
                        null,
                        new HarmonyMethod(typeof(GameCompat).GetMethod("ForceCharaToggleExtension", BindingFlags.Static | BindingFlags.NonPublic)),
                        null, null, null);
                    Plugin.Log.LogInfo("maker patch ok: get_tglChaLoadExtension (KKS)");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("maker patch get_tglChaLoadExtension failed: " + e.Message); }
        }

        private static bool MakerLimitedBeforeKKS(
            ChaFileControl __instance,
            string filename,
            ref bool face,
            ref bool body,
            ref bool hair,
            ref bool parameter,
            ref bool coordinate,
            ref bool extension,
            ref bool __result)
        {
            return Loader.HandleMakerLimitedBefore(
                __instance, filename,
                ref face, ref body, ref hair, ref parameter, ref coordinate, ref extension,
                ref __result);
        }

        private static void ForceCharaToggleExtension(UnityEngine.UI.Toggle __result)
        {
            if (__result == null || __result.isOn) return;
            if (!Plugin.Enabled.Value) return;
            if (!ReflectionUtil.InMakerNow()) return;
            __result.isOn = true;
        }

        internal static void UnloadStudioCheckScene()
        {
            Manager.Scene.Unload(false);
        }

        internal static void LoadStudioCheckScene()
        {
            Manager.Scene.LoadReserve(new Manager.Scene.Data
            {
                levelName = "StudioCheck",
                isAdd = true
            }, false);
        }

        /// <summary>单次直通合并读取服装卡后，补齐 KKS 原生 OCICharFemale.LoadClothesFile 收尾逻辑（胸重/FK重置/裙摆动态骨）。</summary>
        internal static void FinalizeStudioCoordinateLoad(OCIChar ch)
        {
            OCICharFemale female = ch as OCICharFemale;
            if (female == null || ch.charInfo == null) return;
            try { if (female.female != null) female.female.UpdateBustSoftnessAndGravity(); } catch { }
            try
            {
                if (ch.oiCharInfo != null && ch.oiCharInfo.activeFK != null && ch.oiCharInfo.activeFK.Length > 6)
                {
                    ch.ActiveFK(OIBoneInfo.BoneGroup.Skirt, false, ch.oiCharInfo.enableFK);
                    if (ch.fkCtrl != null) ch.fkCtrl.ResetUsedBone(ch);
                    ch.skirtDynamic = AddObjectFemale.GetSkirtDynamic(ch.charInfo.objClothes);
                    ch.ActiveFK(OIBoneInfo.BoneGroup.Skirt, ch.oiCharInfo.activeFK[6], ch.oiCharInfo.enableFK);
                }
                else
                {
                    ch.skirtDynamic = AddObjectFemale.GetSkirtDynamic(ch.charInfo.objClothes);
                }
            }
            catch { }
        }
    }
}
