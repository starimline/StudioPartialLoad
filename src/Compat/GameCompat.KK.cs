using System;
using System.Reflection;
using HarmonyLib;
using Studio;

namespace StudioPartialLoad
{
    /// <summary>
    /// Koikatsu (KK, Unity 5.6.2f1 / .NET 3.5) 独立平台适配层。
    /// 仅在编译 KK 目标时参与编译，与 KKS 平台代码物理隔离，行为与 v0.9.11 完全等价。
    /// </summary>
    internal static class GameCompat
    {
        internal const string AssemblyDescriptionText =
            "Fine-grained partial card loader and built-in drag-and-drop for Koikatsu (Maker & CharaStudio).";

        internal const string CoordLoadOptionGuid = "com.jim60105.kk.coordinateloadoption";
        internal const string PushupAssemblyName = "KK_Pushup";
        internal const string SliderHighlightDllName = "KK_SliderHighlight.dll";
        internal const int DefaultCoordCount = 7;

        internal static readonly string[] MeListKeys =
        {
            "RendererPropertyList",
            "MaterialNamePropertyList",
            "MaterialFloatPropertyList",
            "MaterialKeywordPropertyList",
            "MaterialColorPropertyList",
            "MaterialTexturePropertyList",
            "MaterialShaderList",
            "MaterialCopyList",
            "ProjectorPropertyList"
        };

        internal static bool IsMeShaderParamList(string key)
        {
            return key == "MaterialShaderList"
                || key == "MaterialFloatPropertyList"
                || key == "MaterialColorPropertyList"
                || key == "MaterialKeywordPropertyList"
                || key == "MaterialTexturePropertyList";
        }

        internal static bool LoadSourceCharaCard(ChaFileControl src, string path)
        {
            return src != null && src.LoadCharaFile(path, 255, true, true);
        }

        internal static void CopyExtraCharaInfo(ChaFileControl dst, ChaFileControl src)
        {
            // KK 无 ChaFileAbout 扩展段，保持空操作
        }

        internal static void CallLoadFileLimitedAll(ChaFileControl target, string path, byte sex)
        {
            target.LoadFileLimited(path, sex, true, true, true, true, true);
        }

        internal static void PatchMakerPlatform(Harmony harmony)
        {
            try
            {
                MethodInfo limited = typeof(ChaFileControl).GetMethod("LoadFileLimited",
                    new Type[] { typeof(string), typeof(byte), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                if (limited != null)
                {
                    harmony.Patch(limited,
                        new HarmonyMethod(typeof(GameCompat).GetMethod("MakerLimitedBeforeKK", BindingFlags.Static | BindingFlags.NonPublic)),
                        null, null, null, null);
                    Plugin.Log.LogInfo("maker patch ok: LoadFileLimited (KK 7-arg unified takeover)");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("maker patch LoadFileLimited failed: " + e.Message); }
        }

        private static bool MakerLimitedBeforeKK(
            ChaFileControl __instance,
            string filename,
            ref bool face,
            ref bool body,
            ref bool hair,
            ref bool parameter,
            ref bool coordinate,
            ref bool __result)
        {
            bool dummyExtension = true;
            return Loader.HandleMakerLimitedBefore(
                __instance, filename,
                ref face, ref body, ref hair, ref parameter, ref coordinate, ref dummyExtension,
                ref __result);
        }

        internal static void UnloadStudioCheckScene()
        {
            Manager.Scene.Instance.UnLoad();
        }

        internal static void LoadStudioCheckScene()
        {
            Manager.Scene.Instance.LoadReserve(new Manager.Scene.Data
            {
                levelName = "StudioCheck",
                isAdd = true
            }, false);
        }

        /// <summary>单次直通合并读取服装卡后，补齐 KK 原生 OCICharFemale.LoadClothesFile 收尾逻辑（胸重/裙摆动态骨/FK）。</summary>
        internal static void FinalizeStudioCoordinateLoad(OCIChar ch)
        {
            OCICharFemale female = ch as OCICharFemale;
            if (female == null || ch.charInfo == null) return;
            try { if (female.female != null) female.female.UpdateBustSoftnessAndGravity(); } catch { }
            try { ch.skirtDynamic = AddObjectFemale.GetSkirtDynamic(ch.charInfo.objClothes); } catch { }
            try
            {
                if (ch.oiCharInfo != null && ch.oiCharInfo.activeFK != null && ch.oiCharInfo.activeFK.Length > 6)
                    ch.ActiveFK(OIBoneInfo.BoneGroup.Skirt, ch.oiCharInfo.activeFK[6], ch.oiCharInfo.enableFK);
            }
            catch { }
        }
    }
}
