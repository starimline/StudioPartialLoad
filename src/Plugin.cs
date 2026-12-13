using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Studio;
using UnityEngine;

[assembly: AssemblyTitle("Studio Partial Load")]
[assembly: AssemblyDescription("Fine-grained partial card loader and built-in drag-and-drop for Koikatsu (Maker & CharaStudio).")]
[assembly: AssemblyCompany("Starimline")]
[assembly: AssemblyProduct("Studio Partial Load")]
[assembly: AssemblyCopyright("Copyright (c) Starimline")]
[assembly: AssemblyVersion("0.9.11.0")]
[assembly: AssemblyFileVersion("0.9.11.0")]

namespace StudioPartialLoad
{
    /// <summary>ConfigurationManager 属性标记（用于控制 F1 界面隐藏内部持久化状态与排序）。</summary>
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;
        public int? Order;
    }

    /// <summary>Studio Partial Load v0.9.11 by Starimline</summary>
    [BepInPlugin(Guid, "Studio Partial Load", Version)]
    [BepInDependency("com.bepis.bepinex.extendedsave", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.joan6694.illusionplugins.moreaccessories", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.deathweasel.bepinex.materialeditor", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("KKABMX.Core", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.deathweasel.bepinex.pushup", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.jim60105.kk.coordinateloadoption", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.deathweasel.bepinex.moreoutfits", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("keelhauled.draganddrop", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.starimline.partialload";
        public const string Author = "Starimline";
        public const string Version = "0.9.11";

        internal static ManualLogSource Log;

        // F1 可见核心配置（极简 5 项：General 5 项，严禁新增拖拽或兼容开关）
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyboardShortcut> ToggleKey;
        internal static ConfigEntry<string> UiLanguage;
        internal static ConfigEntry<bool> ShowHoverTooltips;
        internal static ConfigEntry<bool> ShowContourHighlight;

        // 后台静默持久化的窗口与界面状态（Browsable = false，不污染 F1 设置页）
        internal static ConfigEntry<int> Tab;
        internal static ConfigEntry<int> WindowX;
        internal static ConfigEntry<int> WindowY;
        internal static ConfigEntry<int> WindowW;
        internal static ConfigEntry<int> PanelH;
        internal static ConfigEntry<bool> Detailed;

        internal static Harmony HarmonyInst;

        // 人物卡 19 项细分读取选项（会话态，不写进配置；每次启动恢复全选）
        internal static bool CFace = true, CBody = true, CBodyHeightHead = true, CBodySkinBase = true, CHair = true, CInfo = true;
        internal static bool CClothes = true, CClothesOverlays = true, CClothesAcc = true, CHairAcc = true;
        internal static bool CFaceOverlay = true, CBodyOverlay = true, CEyeOverlay = true;
        internal static bool CFaceBone = true, CBodyBone = true, CClothesBone = true;
        internal static bool CFaceMat = true, CEyeMat = true, CBodyMat = true;

        // 服装卡 6 项统一读取选项（拆分身体骨骼 / 服装骨骼）+ 9 部位细选（会话态）
        internal static bool KClothes = true, KClothesOverlays = true, KClothesAcc = true, KHairAcc = true;
        internal static bool KBodyBone = true, KClothesBone = true;
        internal static bool Kind0 = true, Kind1 = true, Kind2 = true, Kind3 = true, Kind4 = true;
        internal static bool Kind5 = true, Kind6 = true, Kind7 = true, Kind8 = true;

        internal static Font UIFont;
        internal static bool Bypass;
        internal static bool SkipMakerHooks;

        internal static bool AnyCharacterSelected()
        {
            return CFace || CBody || CBodyHeightHead || CBodySkinBase || CHair || CInfo
                || CClothes || CClothesOverlays || CClothesAcc || CHairAcc
                || CFaceOverlay || CBodyOverlay || CEyeOverlay
                || CFaceBone || CBodyBone || CClothesBone
                || CFaceMat || CEyeMat || CBodyMat;
        }

        internal static bool AllCharacterSelected()
        {
            return CFace && CBody && CBodyHeightHead && CBodySkinBase && CHair && CInfo
                && CClothes && CClothesOverlays && CClothesAcc && CHairAcc
                && CFaceOverlay && CBodyOverlay && CEyeOverlay
                && CFaceBone && CBodyBone && CClothesBone
                && CFaceMat && CEyeMat && CBodyMat;
        }

        internal static bool AnyCoordinateSelected()
        {
            return KClothes || KClothesOverlays || KClothesAcc || KHairAcc || KBodyBone || KClothesBone;
        }

        internal static bool AllCoordinateMainSelected()
        {
            return KClothes && KClothesOverlays && KClothesAcc && KHairAcc && KBodyBone && KClothesBone;
        }

        internal static void ResetSelectionsToDefault()
        {
            CFace = true; CBody = true; CBodyHeightHead = true; CBodySkinBase = true; CHair = true; CInfo = true;
            CClothes = true; CClothesOverlays = true; CClothesAcc = true; CHairAcc = true;
            CFaceOverlay = true; CBodyOverlay = true; CEyeOverlay = true;
            CFaceBone = true; CBodyBone = true; CClothesBone = true;
            CFaceMat = true; CEyeMat = true; CBodyMat = true;
            KClothes = true; KClothesOverlays = true; KClothesAcc = true; KHairAcc = true;
            KBodyBone = true; KClothesBone = true;
            Kind0 = true; Kind1 = true; Kind2 = true; Kind3 = true; Kind4 = true;
            Kind5 = true; Kind6 = true; Kind7 = true; Kind8 = true;
            if (Tab != null) Tab.Value = 0;
            if (Detailed != null) Detailed.Value = false;
        }

        private static ConfigDescription HiddenDesc(string desc)
        {
            ConfigurationManagerAttributes attr = new ConfigurationManagerAttributes();
            attr.Browsable = false;
            return new ConfigDescription(desc, null, attr);
        }

        private static ConfigDescription OrderedDesc(string desc, int order, AcceptableValueBase acceptable)
        {
            ConfigurationManagerAttributes attr = new ConfigurationManagerAttributes();
            attr.Order = order;
            return new ConfigDescription(desc, acceptable, attr);
        }

        private void Awake()
        {
            Log = Logger;

            // --- General (5 项可见) ---
            Enabled = Config.Bind("General", "Enabled", false,
                OrderedDesc("启用部分读取", 40, null));
            ToggleKey = Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.L, KeyCode.LeftControl),
                OrderedDesc("打开/隐藏部分读取面板的快捷键", 30, null));
            UiLanguage = Config.Bind("General", "Language", "CN",
                OrderedDesc("界面语言", 20, new AcceptableValueList<string>("CN", "EN")));
            ShowHoverTooltips = Config.Bind("General", "ShowHoverTooltips", true,
                OrderedDesc("在窗口底栏显示悬停按钮与选项的简短说明", 10, null));
            ShowContourHighlight = Config.Bind("General", "ShowContourHighlight", true,
                OrderedDesc("悬停服装部位或饰品槽位时在角色模型上显示轮廓高亮", 5, null));
            ShowContourHighlight.SettingChanged += delegate { if (!ShowContourHighlight.Value) ContourHighlighter.Clear(); };
            Enabled.SettingChanged += delegate { PartialLoadWindow.NotifyExternalStateChanged(); };
            UiLanguage.SettingChanged += delegate { PartialLoadWindow.NotifyExternalStateChanged(); };
            ShowHoverTooltips.SettingChanged += delegate { PartialLoadWindow.NotifyExternalStateChanged(); };

            // --- Window / Internal UI State (全部 Browsable = false，不显示在 F1) ---
            Tab = Config.Bind("Window", "Tab", 0, HiddenDesc("当前页签 0=人物卡 1=服装卡"));
            WindowX = Config.Bind("Window", "X", 300, HiddenDesc("窗口 X 坐标"));
            WindowY = Config.Bind("Window", "Y", 180, HiddenDesc("窗口 Y 坐标"));
            WindowW = Config.Bind("Window", "Width", 640, HiddenDesc("窗口宽度 (460~1400)"));
            PanelH = Config.Bind("Window", "PanelHeight", 260, HiddenDesc("服装细分面板高度"));
            Detailed = Config.Bind("Window", "Detailed", false, HiddenDesc("展开服装卡细分面板"));

            CleanOrphanedConfigEntries();
            CleanupStaleCacheFiles();
            ResetSelectionsToDefault();

            try
            {
                UIFont = Font.CreateDynamicFontFromOSFont(
                    new string[] { "Microsoft YaHei", "微软雅黑", "SimHei", "SimSun", "Arial" }, 14);
            }
            catch { }

            try
            {
                Harmony harmony = new Harmony(Guid);
                HarmonyInst = harmony;
                harmony.PatchAll(Assembly.GetExecutingAssembly());
                Loader.PatchExtendedSave(harmony);
                Loader.PatchMaker(harmony);
                MaterialEditBridge.EnsurePatchedNow();
                int n = 0;
                foreach (MethodBase mb in harmony.GetPatchedMethods()) n++;
                Log.LogInfo("Hooks installed: " + n + " methods patched.");
            }
            catch (Exception e) { Log.LogDebug("Harmony patch init error: " + e); }

            Log.LogInfo("Studio Partial Load " + Version + " by " + Author + " loaded.");
        }

        private void Start()
        {
            try { DragDropManager.Initialize(); }
            catch (Exception e) { Log.LogDebug("DragDropManager.Initialize error: " + e.Message); }
            try { ContourHighlighter.Initialize(); }
            catch (Exception e) { Log.LogDebug("ContourHighlighter.Initialize error: " + e.Message); }
        }

        private void CleanOrphanedConfigEntries()
        {
            try
            {
                PropertyInfo orphanProp = typeof(ConfigFile).GetProperty("OrphanedEntries",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (orphanProp == null) return;
                IDictionary orphans = orphanProp.GetValue(Config, null) as IDictionary;
                if (orphans != null && orphans.Count > 0)
                {
                    int cnt = orphans.Count;
                    orphans.Clear();
                    Config.Save();
                    Log.LogInfo("Cleaned " + cnt + " legacy orphaned config entries.");
                }
            }
            catch { }
        }

        private void CleanupStaleCacheFiles()
        {
            try
            {
                string dir = Path.Combine(Path.Combine(Paths.BepInExRootPath, "cache"), "StudioPartialLoad");
                if (!Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir, "sl_*.png");
                int removed = 0;
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.Delete(files[i]); removed++; }
                    catch { }
                }
                if (removed > 0) Log.LogInfo("Cleaned " + removed + " stale temp card(s) from cache.");
            }
            catch { }
        }

        private void OnDestroy()
        {
            PartialLoadWindow.Shutdown();
            ContourHighlighter.Shutdown();
            DragDropManager.Shutdown();
            Loader.ClearUndoSnapshot();
        }

        private void Update()
        {
            Loader.Tick();
            DragDropManager.Tick();
            PartialLoadWindow.Tick();
        }
    }

    /// <summary>供脚本/测试调用的公共接口（保持向后兼容）。</summary>
    public static class PartialLoadApi
    {
        public static int LockHairAccessories(OCIChar ch) { return Loader.LockHairAccessories(ch != null ? ch.charInfo : null); }
        public static void ClearHairLock(OCIChar ch) { Loader.ClearHairLock(ch != null ? ch.charInfo : null); }
        public static int[] GetLockedSlots(OCIChar ch) { return Loader.LockedSlots(ch != null ? ch.charInfo : null); }
    }
}
