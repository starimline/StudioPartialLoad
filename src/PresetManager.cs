using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using BepInEx;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.11.0 自定义勾选预设管理器（KK & KKS 双端通用）：
    /// - 每条预设保存为独立 UTF-8 纯文本 .ini 文件，零外部依赖，便于备份与分享；
    /// - 人物卡目录：BepInEx\config\StudioPartialLoad\Presets\Chara\*.ini（保存全部 19 项）；
    /// - 服装卡目录：BepInEx\config\StudioPartialLoad\Presets\Coord\*.ini（保存 6 项主开关 + 9 服装部位 + 覆盖/追加模式）。
    /// </summary>
    internal static class PresetManager
    {
        internal sealed class PresetEntry
        {
            public bool IsCoord;
            public string Name;
            public string FilePath;
            public string CountLabel;

            // 人物卡 19 项
            public bool CFace, CBody, CBodyHeightHead, CBodySkinBase, CHair, CInfo;
            public bool CClothes, CClothesOverlays, CClothesAcc, CHairAcc;
            public bool CFaceOverlay, CBodyOverlay, CEyeOverlay;
            public bool CFaceBone, CBodyBone, CClothesBone;
            public bool CFaceMat, CEyeMat, CBodyMat;

            // 服装卡 6 项 + 9 部位 + 模式
            public bool KClothes, KClothesOverlays, KClothesAcc, KHairAcc, KBodyBone, KClothesBone;
            public bool Kind0, Kind1, Kind2, Kind3, Kind4, Kind5, Kind6, Kind7, Kind8;
            public bool AppendMode;
        }

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        internal static string GetPresetDir(bool isCoord)
        {
            string root = Path.Combine(Paths.ConfigPath, "StudioPartialLoad");
            string presets = Path.Combine(root, "Presets");
            return Path.Combine(presets, isCoord ? "Coord" : "Chara");
        }

        private static void EnsureDir(string dir)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        }

        internal static List<PresetEntry> ListPresets(bool isCoord)
        {
            List<PresetEntry> list = new List<PresetEntry>();
            try
            {
                string dir = GetPresetDir(isCoord);
                if (!Directory.Exists(dir)) return list;
                string[] files = Directory.GetFiles(dir, "*.ini");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    PresetEntry e = TryLoadFile(files[i], isCoord);
                    if (e != null) list.Add(e);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("PresetManager.ListPresets failed: " + ex.Message);
            }
            return list;
        }

        private static PresetEntry TryLoadFile(string path, bool expectedCoord)
        {
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k.Length > 0) kv[k] = v;
                }

                string typeVal;
                if (kv.TryGetValue("Type", out typeVal))
                {
                    bool fileIsCoord = string.Equals(typeVal, "Coordinate", StringComparison.OrdinalIgnoreCase);
                    if (fileIsCoord != expectedCoord) return null;
                }

                PresetEntry e = new PresetEntry();
                e.IsCoord = expectedCoord;
                e.FilePath = path;

                string nameVal;
                if (kv.TryGetValue("Name", out nameVal) && !string.IsNullOrEmpty(nameVal))
                    e.Name = nameVal;
                else
                    e.Name = Path.GetFileNameWithoutExtension(path);

                if (!expectedCoord)
                {
                    e.CFace = ReadBool(kv, "CFace", false);
                    e.CBody = ReadBool(kv, "CBody", false);
                    e.CBodyHeightHead = ReadBool(kv, "CBodyHeightHead", false);
                    e.CBodySkinBase = ReadBool(kv, "CBodySkinBase", false);
                    e.CHair = ReadBool(kv, "CHair", false);
                    e.CInfo = ReadBool(kv, "CInfo", false);
                    e.CClothes = ReadBool(kv, "CClothes", false);
                    e.CClothesOverlays = ReadBool(kv, "CClothesOverlays", false);
                    e.CClothesAcc = ReadBool(kv, "CClothesAcc", false);
                    e.CHairAcc = ReadBool(kv, "CHairAcc", false);
                    e.CFaceOverlay = ReadBool(kv, "CFaceOverlay", false);
                    e.CBodyOverlay = ReadBool(kv, "CBodyOverlay", false);
                    e.CEyeOverlay = ReadBool(kv, "CEyeOverlay", false);
                    e.CFaceBone = ReadBool(kv, "CFaceBone", false);
                    e.CBodyBone = ReadBool(kv, "CBodyBone", false);
                    e.CClothesBone = ReadBool(kv, "CClothesBone", false);
                    e.CFaceMat = ReadBool(kv, "CFaceMat", false);
                    e.CEyeMat = ReadBool(kv, "CEyeMat", false);
                    e.CBodyMat = ReadBool(kv, "CBodyMat", false);
                    e.CountLabel = CountCharSelected(e) + "/19";
                }
                else
                {
                    e.KClothes = ReadBool(kv, "KClothes", false);
                    e.KClothesOverlays = ReadBool(kv, "KClothesOverlays", false);
                    e.KClothesAcc = ReadBool(kv, "KClothesAcc", false);
                    e.KHairAcc = ReadBool(kv, "KHairAcc", false);
                    e.KBodyBone = ReadBool(kv, "KBodyBone", false);
                    e.KClothesBone = ReadBool(kv, "KClothesBone", false);
                    e.Kind0 = ReadBool(kv, "Kind0", true);
                    e.Kind1 = ReadBool(kv, "Kind1", true);
                    e.Kind2 = ReadBool(kv, "Kind2", true);
                    e.Kind3 = ReadBool(kv, "Kind3", true);
                    e.Kind4 = ReadBool(kv, "Kind4", true);
                    e.Kind5 = ReadBool(kv, "Kind5", true);
                    e.Kind6 = ReadBool(kv, "Kind6", true);
                    e.Kind7 = ReadBool(kv, "Kind7", true);
                    e.Kind8 = ReadBool(kv, "Kind8", true);
                    e.AppendMode = ReadBool(kv, "AppendMode", false);
                    e.CountLabel = CountCoordSelected(e) + "/6" + (e.AppendMode ? " +" : "");
                }
                return e;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug("PresetManager skip invalid file " + path + ": " + ex.Message);
                return null;
            }
        }

        private static bool ReadBool(Dictionary<string, string> kv, string key, bool fallback)
        {
            string s;
            if (!kv.TryGetValue(key, out s)) return fallback;
            if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
            if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || s == "0") return false;
            return fallback;
        }

        private static int CountCharSelected(PresetEntry e)
        {
            int n = 0;
            if (e.CFace) n++; if (e.CBody) n++; if (e.CBodyHeightHead) n++; if (e.CBodySkinBase) n++;
            if (e.CHair) n++; if (e.CInfo) n++; if (e.CClothes) n++; if (e.CClothesOverlays) n++;
            if (e.CClothesAcc) n++; if (e.CHairAcc) n++; if (e.CFaceOverlay) n++; if (e.CBodyOverlay) n++;
            if (e.CEyeOverlay) n++; if (e.CFaceBone) n++; if (e.CBodyBone) n++; if (e.CClothesBone) n++;
            if (e.CFaceMat) n++; if (e.CEyeMat) n++; if (e.CBodyMat) n++;
            return n;
        }

        private static int CountCoordSelected(PresetEntry e)
        {
            int n = 0;
            if (e.KClothes) n++; if (e.KClothesOverlays) n++; if (e.KClothesAcc) n++;
            if (e.KHairAcc) n++; if (e.KBodyBone) n++; if (e.KClothesBone) n++;
            return n;
        }

        internal static string SanitizePresetName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch < 32) continue;
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (ch == invalid[j]) { bad = true; break; }
                }
                if (!bad) sb.Append(ch);
            }
            string cleaned = sb.ToString().Trim().TrimEnd('.');
            if (cleaned.Length > 48) cleaned = cleaned.Substring(0, 48).Trim();
            return cleaned;
        }

        private static string GenerateNextAutoName(string dir, bool isEnglish)
        {
            string prefix = isEnglish ? "Preset " : "自定义 ";
            for (int i = 1; i <= 999; i++)
            {
                string candidate = prefix + i;
                string path = Path.Combine(dir, candidate + ".ini");
                if (!File.Exists(path)) return candidate;
            }
            return prefix + DateTime.Now.ToString("HHmmss");
        }

        internal static bool SaveCurrentAsPreset(bool isCoord, string rawName, bool isEnglish, out string savedName, out string error)
        {
            savedName = string.Empty;
            error = string.Empty;
            try
            {
                string dir = GetPresetDir(isCoord);
                EnsureDir(dir);

                string name = SanitizePresetName(rawName);
                if (string.IsNullOrEmpty(name))
                    name = GenerateNextAutoName(dir, isEnglish);

                string path = Path.Combine(dir, name + ".ini");
                WriteCurrentToPath(isCoord, name, path);
                savedName = name;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Plugin.Log.LogWarning("PresetManager.SaveCurrentAsPreset failed: " + ex.Message);
                return false;
            }
        }

        internal static bool OverwritePreset(PresetEntry entry, out string error)
        {
            error = string.Empty;
            if (entry == null || string.IsNullOrEmpty(entry.FilePath))
            {
                error = "Invalid preset";
                return false;
            }
            try
            {
                string dir = Path.GetDirectoryName(entry.FilePath);
                if (!string.IsNullOrEmpty(dir)) EnsureDir(dir);
                WriteCurrentToPath(entry.IsCoord, entry.Name, entry.FilePath);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Plugin.Log.LogWarning("PresetManager.OverwritePreset failed: " + ex.Message);
                return false;
            }
        }

        private static void WriteCurrentToPath(bool isCoord, string name, string path)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.AppendLine("# Studio Partial Load Preset");
            sb.AppendLine("Type=" + (isCoord ? "Coordinate" : "Character"));
            sb.AppendLine("Version=1");
            sb.AppendLine("Name=" + name);
            if (!isCoord)
            {
                AppendBool(sb, "CFace", Plugin.CFace);
                AppendBool(sb, "CBody", Plugin.CBody);
                AppendBool(sb, "CBodyHeightHead", Plugin.CBodyHeightHead);
                AppendBool(sb, "CBodySkinBase", Plugin.CBodySkinBase);
                AppendBool(sb, "CHair", Plugin.CHair);
                AppendBool(sb, "CInfo", Plugin.CInfo);
                AppendBool(sb, "CClothes", Plugin.CClothes);
                AppendBool(sb, "CClothesOverlays", Plugin.CClothesOverlays);
                AppendBool(sb, "CClothesAcc", Plugin.CClothesAcc);
                AppendBool(sb, "CHairAcc", Plugin.CHairAcc);
                AppendBool(sb, "CFaceOverlay", Plugin.CFaceOverlay);
                AppendBool(sb, "CBodyOverlay", Plugin.CBodyOverlay);
                AppendBool(sb, "CEyeOverlay", Plugin.CEyeOverlay);
                AppendBool(sb, "CFaceBone", Plugin.CFaceBone);
                AppendBool(sb, "CBodyBone", Plugin.CBodyBone);
                AppendBool(sb, "CClothesBone", Plugin.CClothesBone);
                AppendBool(sb, "CFaceMat", Plugin.CFaceMat);
                AppendBool(sb, "CEyeMat", Plugin.CEyeMat);
                AppendBool(sb, "CBodyMat", Plugin.CBodyMat);
            }
            else
            {
                AppendBool(sb, "KClothes", Plugin.KClothes);
                AppendBool(sb, "KClothesOverlays", Plugin.KClothesOverlays);
                AppendBool(sb, "KClothesAcc", Plugin.KClothesAcc);
                AppendBool(sb, "KHairAcc", Plugin.KHairAcc);
                AppendBool(sb, "KBodyBone", Plugin.KBodyBone);
                AppendBool(sb, "KClothesBone", Plugin.KClothesBone);
                AppendBool(sb, "Kind0", Plugin.Kind0);
                AppendBool(sb, "Kind1", Plugin.Kind1);
                AppendBool(sb, "Kind2", Plugin.Kind2);
                AppendBool(sb, "Kind3", Plugin.Kind3);
                AppendBool(sb, "Kind4", Plugin.Kind4);
                AppendBool(sb, "Kind5", Plugin.Kind5);
                AppendBool(sb, "Kind6", Plugin.Kind6);
                AppendBool(sb, "Kind7", Plugin.Kind7);
                AppendBool(sb, "Kind8", Plugin.Kind8);
                AppendBool(sb, "AppendMode", Loader.AppendMode);
            }
            File.WriteAllText(path, sb.ToString(), Utf8NoBom);
        }

        private static void AppendBool(StringBuilder sb, string key, bool value)
        {
            sb.Append(key).Append('=').AppendLine(value ? "true" : "false");
        }

        internal static void ApplyPreset(PresetEntry e)
        {
            if (e == null) return;
            if (!e.IsCoord)
            {
                Plugin.CFace = e.CFace;
                Plugin.CBody = e.CBody;
                Plugin.CBodyHeightHead = e.CBodyHeightHead;
                Plugin.CBodySkinBase = e.CBodySkinBase;
                Plugin.CHair = e.CHair;
                Plugin.CInfo = e.CInfo;
                Plugin.CClothes = e.CClothes;
                Plugin.CClothesOverlays = e.CClothesOverlays;
                Plugin.CClothesAcc = e.CClothesAcc;
                Plugin.CHairAcc = e.CHairAcc;
                Plugin.CFaceOverlay = e.CFaceOverlay;
                Plugin.CBodyOverlay = e.CBodyOverlay;
                Plugin.CEyeOverlay = e.CEyeOverlay;
                Plugin.CFaceBone = e.CFaceBone;
                Plugin.CBodyBone = e.CBodyBone;
                Plugin.CClothesBone = e.CClothesBone;
                Plugin.CFaceMat = e.CFaceMat;
                Plugin.CEyeMat = e.CEyeMat;
                Plugin.CBodyMat = e.CBodyMat;
            }
            else
            {
                Plugin.KClothes = e.KClothes;
                Plugin.KClothesOverlays = e.KClothesOverlays;
                Plugin.KClothesAcc = e.KClothesAcc;
                Plugin.KHairAcc = e.KHairAcc;
                Plugin.KBodyBone = e.KBodyBone;
                Plugin.KClothesBone = e.KClothesBone;
                Plugin.Kind0 = e.Kind0;
                Plugin.Kind1 = e.Kind1;
                Plugin.Kind2 = e.Kind2;
                Plugin.Kind3 = e.Kind3;
                Plugin.Kind4 = e.Kind4;
                Plugin.Kind5 = e.Kind5;
                Plugin.Kind6 = e.Kind6;
                Plugin.Kind7 = e.Kind7;
                Plugin.Kind8 = e.Kind8;
                Loader.AppendMode = e.AppendMode;
                Loader.KeepAllSlotsFlag = false;
                Loader.KeepSlots.Clear();
            }
        }

        internal static bool MatchesCurrent(PresetEntry e)
        {
            if (e == null) return false;
            if (!e.IsCoord)
            {
                return e.CFace == Plugin.CFace
                    && e.CBody == Plugin.CBody
                    && e.CBodyHeightHead == Plugin.CBodyHeightHead
                    && e.CBodySkinBase == Plugin.CBodySkinBase
                    && e.CHair == Plugin.CHair
                    && e.CInfo == Plugin.CInfo
                    && e.CClothes == Plugin.CClothes
                    && e.CClothesOverlays == Plugin.CClothesOverlays
                    && e.CClothesAcc == Plugin.CClothesAcc
                    && e.CHairAcc == Plugin.CHairAcc
                    && e.CFaceOverlay == Plugin.CFaceOverlay
                    && e.CBodyOverlay == Plugin.CBodyOverlay
                    && e.CEyeOverlay == Plugin.CEyeOverlay
                    && e.CFaceBone == Plugin.CFaceBone
                    && e.CBodyBone == Plugin.CBodyBone
                    && e.CClothesBone == Plugin.CClothesBone
                    && e.CFaceMat == Plugin.CFaceMat
                    && e.CEyeMat == Plugin.CEyeMat
                    && e.CBodyMat == Plugin.CBodyMat;
            }
            return e.KClothes == Plugin.KClothes
                && e.KClothesOverlays == Plugin.KClothesOverlays
                && e.KClothesAcc == Plugin.KClothesAcc
                && e.KHairAcc == Plugin.KHairAcc
                && e.KBodyBone == Plugin.KBodyBone
                && e.KClothesBone == Plugin.KClothesBone
                && e.Kind0 == Plugin.Kind0
                && e.Kind1 == Plugin.Kind1
                && e.Kind2 == Plugin.Kind2
                && e.Kind3 == Plugin.Kind3
                && e.Kind4 == Plugin.Kind4
                && e.Kind5 == Plugin.Kind5
                && e.Kind6 == Plugin.Kind6
                && e.Kind7 == Plugin.Kind7
                && e.Kind8 == Plugin.Kind8
                && e.AppendMode == Loader.AppendMode;
        }

        internal static bool DeletePreset(PresetEntry e, out string error)
        {
            error = string.Empty;
            if (e == null || string.IsNullOrEmpty(e.FilePath))
            {
                error = "Invalid preset";
                return false;
            }
            try
            {
                if (File.Exists(e.FilePath)) File.Delete(e.FilePath);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Plugin.Log.LogWarning("PresetManager.DeletePreset failed: " + ex.Message);
                return false;
            }
        }

        internal static void OpenPresetFolder(bool isCoord)
        {
            try
            {
                string dir = GetPresetDir(isCoord);
                EnsureDir(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("PresetManager.OpenPresetFolder failed: " + ex.Message);
            }
        }
    }
}
