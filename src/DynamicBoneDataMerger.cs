using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using ExtensibleSaveFormat;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.11.1 DBDE（org.njaecha.plugins.dbde）与 DBE（com.deathweasel.bepinex.dynamicboneeditor）
    /// 全链路按域合并与实时内存清理器：
    /// 根治换装/换裙时，SafeSaveLiveCharaFile 触发 DBDE.OnCardBeingSaved → RefreshBoneList 固化旧裙参数，
    /// 以及 DBDEHooks.ChangeClothsBotPostfix → ClothesChanged 把内存残留旧裙参数（如大 Radius / 硬 Stiffness）
    /// 覆写到新裙子上导致裙子背后翘起的问题。
    /// </summary>
    internal static class DynamicBoneDataMerger
    {
        internal const string DbdeId = "org.njaecha.plugins.dbde";
        internal const string DbeId = "com.deathweasel.bepinex.dynamicboneeditor";

        private static readonly string[] ClothesPathHints =
        {
            "cf_j_sk_", "cf_d_sk_", "cf_s_sk_", "cf_d_skirt", "cf_j_skirt",
            "ct_clothes", "c_t_skirt", "skirt", "ribbon", "necktie", "bowtie",
            "sleeve", "cape", "mantle", "collar", "apron", "frill", "scarf",
            "panty", "bra_", "top_", "bot_", "shoe", "heel", "glove", "sock"
        };

        private static readonly string[] HairPathHints =
        {
            "ct_hair", "cf_j_hair", "a_n_hair", "hair"
        };

        private static readonly string[] ClothesKindLocations =
        {
            "ct_clothesTop",    // 0
            "ct_clothesBot",    // 1
            "ct_clothesBra",    // 2
            "ct_clothesShorts", // 3
            "ct_clothesGloves", // 4
            "ct_clothesPanst",  // 5
            "ct_clothesSocks",  // 6
            "ct_clothesShoes"   // 7 / 8
        };

        // 反射缓存（DBDE / DBE / MessagePack）
        private static bool _refInit;
        private static MethodInfo _mpDeser;
        private static MethodInfo _mpSer;
        private static Type _dbdeCtrlType;
        private static FieldInfo _dbdeEditsField;
        private static FieldInfo _dbdeNotLoadedField;
        private static PropertyInfo _dbdeIsLoadingProp;
        private static FieldInfo _dbdeEditReIdField;
        private static PropertyInfo _dbdeEditPrimaryLocProp;
        private static MethodInfo _dbdeEditSerialiseMethod;
        private static Type _dbeCtrlType;
        private static FieldInfo _dbeDataListField;
        private static Type _dbeItemType;

        private static void EnsureReflection()
        {
            if (_refInit) return;
            _refInit = true;
            try
            {
                Type mp = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                if (mp != null)
                {
                    _mpDeser = ReflectionUtil.FindStaticGenericMethod(mp, "Deserialize", typeof(byte[]));
                    _mpSer = ReflectionUtil.FindStaticGenericMethod(mp, "Serialize", null);
                }
            }
            catch { }

            try
            {
                _dbdeCtrlType = ReflectionUtil.FindLoadedType("DynamicBoneDistributionEditor.DBDECharaController");
                if (_dbdeCtrlType != null)
                {
                    _dbdeEditsField = _dbdeCtrlType.GetField("DistributionEdits",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _dbdeNotLoadedField = _dbdeCtrlType.GetField("DistributionEditsNotLoaded",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _dbdeIsLoadingProp = _dbdeCtrlType.GetProperty("IsLoading",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                Type editType = ReflectionUtil.FindLoadedType("DynamicBoneDistributionEditor.DBDEDynamicBoneEdit");
                if (editType != null)
                {
                    _dbdeEditReIdField = editType.GetField("ReidentificationData",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _dbdeEditPrimaryLocProp = editType.GetProperty("PrimaryLocation",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _dbdeEditSerialiseMethod = editType.GetMethod("Serialise",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null, Type.EmptyTypes, null);
                }
            }
            catch { }

            try
            {
                _dbeCtrlType = ReflectionUtil.FindLoadedType("KK_Plugins.DynamicBoneEditor.CharaController");
                if (_dbeCtrlType != null)
                {
                    _dbeDataListField = _dbeCtrlType.GetField("AccessoryDynamicBoneData",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                _dbeItemType = ReflectionUtil.FindLoadedType("KK_Plugins.DynamicBoneEditor.DynamicBoneData")
                    ?? ReflectionUtil.FindLoadedType("DBDE.KK_Plugins.DynamicBoneEditor.DynamicBoneData");
            }
            catch { }
        }

        // ------------------------------------------------------------ 域分类辅助

        /// <summary>从序列化字节流中提取 PrimaryLocation 中的服装部位索引（0..7，未命中返回 -1）。</summary>
        private static int DetectClothesKindFromTextOrBytes(string primaryLoc, byte[] payloadBytes)
        {
            if (!string.IsNullOrEmpty(primaryLoc))
            {
                for (int k = 0; k < ClothesKindLocations.Length; k++)
                    if (primaryLoc.IndexOf(ClothesKindLocations[k], StringComparison.OrdinalIgnoreCase) >= 0)
                        return k;
            }
            if (payloadBytes != null && payloadBytes.Length > 0)
            {
                // PrimaryLocation 在 MessagePack 字典中以纯 UTF-8 ASCII 串存储，直接子串扫描无需反序列化内部类
                string ascii = Encoding.UTF8.GetString(payloadBytes);
                for (int k = 0; k < ClothesKindLocations.Length; k++)
                    if (ascii.IndexOf(ClothesKindLocations[k], StringComparison.OrdinalIgnoreCase) >= 0)
                        return k;
            }
            return -1;
        }

        private static bool IsHairPrimaryLoc(string primaryLoc, byte[] payloadBytes)
        {
            if (!string.IsNullOrEmpty(primaryLoc)
                && primaryLoc.IndexOf("ct_hair", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (payloadBytes != null && payloadBytes.Length > 0)
            {
                string ascii = Encoding.UTF8.GetString(payloadBytes);
                if (ascii.IndexOf("ct_hair", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>1=身体/胸/股间 2=服装/裙摆 3=头发。</summary>
        private static int ClassifyNormalBoneDomain(string bonePath, string primaryLoc, byte[] payloadBytes)
        {
            if (DetectClothesKindFromTextOrBytes(primaryLoc, payloadBytes) >= 0)
                return 2;
            if (IsHairPrimaryLoc(primaryLoc, payloadBytes))
                return 3;
            if (!string.IsNullOrEmpty(bonePath))
            {
                string low = bonePath.ToLowerInvariant();
                for (int i = 0; i < ClothesPathHints.Length; i++)
                    if (low.IndexOf(ClothesPathHints[i], StringComparison.Ordinal) >= 0) return 2;
                for (int i = 0; i < HairPathHints.Length; i++)
                    if (low.IndexOf(HairPathHints[i], StringComparison.Ordinal) >= 0) return 3;
            }
            return 1;
        }

        private static bool IsClothesKindReplaced(int kindIdx, bool takeClothes, bool[] loadKinds)
        {
            if (!takeClothes) return false;
            if (loadKinds == null || loadKinds.Length < 9) return true;
            if (kindIdx >= 0 && kindIdx <= 6) return loadKinds[kindIdx];
            if (kindIdx == 7) return loadKinds[7] || loadKinds[8];
            // 未标明具体部位的裙摆/服装骨：只要替换了上衣(连衣裙)或下装(裙子)即视为替换
            return loadKinds[0] || loadKinds[1];
        }

        // ------------------------------------------------------------ MessagePack 读写辅助

        private static List<KeyValuePair<string, byte[]>> ReadDbdeNormalList(PluginData pd, string key)
        {
            List<KeyValuePair<string, byte[]>> empty = new List<KeyValuePair<string, byte[]>>();
            if (pd == null || pd.data == null || _mpDeser == null) return empty;
            object raw;
            if (!pd.data.TryGetValue(key, out raw)) return empty;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return empty;
            try
            {
                List<KeyValuePair<string, byte[]>> res = _mpDeser
                    .MakeGenericMethod(typeof(List<KeyValuePair<string, byte[]>>))
                    .Invoke(null, new object[] { bytes }) as List<KeyValuePair<string, byte[]>>;
                return res ?? empty;
            }
            catch { return empty; }
        }

        private static byte[] WriteDbdeNormalList(List<KeyValuePair<string, byte[]>> list)
        {
            if (list == null || list.Count == 0 || _mpSer == null) return null;
            return _mpSer
                .MakeGenericMethod(typeof(List<KeyValuePair<string, byte[]>>))
                .Invoke(null, new object[] { list }) as byte[];
        }

        private static List<KeyValuePair<KeyValuePair<int, string>, byte[]>> ReadDbdeAccList(PluginData pd, string key)
        {
            List<KeyValuePair<KeyValuePair<int, string>, byte[]>> empty =
                new List<KeyValuePair<KeyValuePair<int, string>, byte[]>>();
            if (pd == null || pd.data == null || _mpDeser == null) return empty;
            object raw;
            if (!pd.data.TryGetValue(key, out raw)) return empty;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return empty;
            try
            {
                List<KeyValuePair<KeyValuePair<int, string>, byte[]>> res = _mpDeser
                    .MakeGenericMethod(typeof(List<KeyValuePair<KeyValuePair<int, string>, byte[]>>))
                    .Invoke(null, new object[] { bytes }) as List<KeyValuePair<KeyValuePair<int, string>, byte[]>>;
                return res ?? empty;
            }
            catch { return empty; }
        }

        private static byte[] WriteDbdeAccList(List<KeyValuePair<KeyValuePair<int, string>, byte[]>> list)
        {
            if (list == null || list.Count == 0 || _mpSer == null) return null;
            return _mpSer
                .MakeGenericMethod(typeof(List<KeyValuePair<KeyValuePair<int, string>, byte[]>>))
                .Invoke(null, new object[] { list }) as byte[];
        }

        private static IList ReadDbeList(PluginData pd)
        {
            if (pd == null || pd.data == null || _mpDeser == null || _dbeItemType == null) return null;
            object raw;
            if (!pd.data.TryGetValue("AccessoryDynamicBoneData", out raw)) return null;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                Type listType = typeof(List<>).MakeGenericType(_dbeItemType);
                return _mpDeser.MakeGenericMethod(listType).Invoke(null, new object[] { bytes }) as IList;
            }
            catch { return null; }
        }

        private static byte[] WriteDbeList(IList list)
        {
            if (list == null || list.Count == 0 || _mpSer == null || _dbeItemType == null) return null;
            Type listType = typeof(List<>).MakeGenericType(_dbeItemType);
            return _mpSer.MakeGenericMethod(listType).Invoke(null, new object[] { list }) as byte[];
        }

        private static int GetIntFieldOrProp(object obj, string name, int fallback)
        {
            if (obj == null) return fallback;
            Type t = obj.GetType();
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) { try { return Convert.ToInt32(f.GetValue(obj)); } catch { } }
            PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null) { try { return Convert.ToInt32(p.GetValue(obj, null)); } catch { } }
            return fallback;
        }

        private static void SetIntFieldOrProp(object obj, string name, int val)
        {
            if (obj == null) return;
            Type t = obj.GetType();
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) { try { f.SetValue(obj, val); return; } catch { } }
            PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.CanWrite) { try { p.SetValue(obj, val, null); } catch { } }
        }

        private static object ShallowClone(object obj)
        {
            if (obj == null) return null;
            try
            {
                MethodInfo mc = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                return mc != null ? mc.Invoke(obj, null) : obj;
            }
            catch { return obj; }
        }

        // ------------------------------------------------------------ 人物卡 DBDE & DBE 按域合并（Studio & Maker）

        internal static void MergeCharacterDynamicBoneData(
            ChaFileControl before,
            ChaFileControl src,
            bool takeClothes,
            bool takeClothesBone,
            bool takeBody,
            bool takeBodyBone,
            bool takeHair,
            bool takeClothesAcc,
            bool takeHairAcc,
            int targetCoordCount,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            if (before == null || src == null) return;
            EnsureReflection();
            if (_mpDeser == null || _mpSer == null) return;

            MergeCharacterDbde(before, src, takeClothes, takeClothesBone, takeBody, takeBodyBone,
                takeHair, takeClothesAcc, takeHairAcc, targetCoordCount, accPlan);
            MergeCharacterDbe(before, src, takeClothesAcc, takeHairAcc, targetCoordCount, accPlan);
        }

        private static void MergeCharacterDbde(
            ChaFileControl before,
            ChaFileControl src,
            bool takeClothes,
            bool takeClothesBone,
            bool takeBody,
            bool takeBodyBone,
            bool takeHair,
            bool takeClothesAcc,
            bool takeHairAcc,
            int targetCoordCount,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            try
            {
                PluginData bData = ExtendedSave.GetExtendedDataById(before, DbdeId);
                PluginData sData = ExtendedSave.GetExtendedDataById(src, DbdeId);
                if (bData == null && sData == null) return;

                bool takeClothesDb = takeClothes || takeClothesBone;
                bool takeBodyDb = takeBody || takeBodyBone;
                bool takeHairDb = takeHair;

                PluginData merged = new PluginData();
                merged.version = sData != null ? sData.version : bData.version;
                merged.data = new Dictionary<string, object>();

                int count = Math.Max(GameCompat.DefaultCoordCount, targetCoordCount);
                int totalNormal = 0;
                int totalAcc = 0;

                for (int c = 0; c < count; c++)
                {
                    // 1) NormalEdits{c} 按 身体 / 服装裙摆 / 头发 三域精确合并
                    string nKey = "NormalEdits" + c;
                    List<KeyValuePair<string, byte[]>> bNormals = ReadDbdeNormalList(bData, nKey);
                    List<KeyValuePair<string, byte[]>> sNormals = ReadDbdeNormalList(sData, nKey);
                    List<KeyValuePair<string, byte[]>> outNormals = new List<KeyValuePair<string, byte[]>>();
                    HashSet<string> seenPaths = new HashSet<string>(StringComparer.Ordinal);

                    // 先合入新卡被勾选域
                    for (int i = 0; i < sNormals.Count; i++)
                    {
                        KeyValuePair<string, byte[]> kv = sNormals[i];
                        int dom = ClassifyNormalBoneDomain(kv.Key, null, kv.Value);
                        bool take = (dom == 2 && takeClothesDb) || (dom == 3 && takeHairDb) || (dom == 1 && takeBodyDb);
                        if (!take) continue;
                        if (!string.IsNullOrEmpty(kv.Key) && !seenPaths.Add(kv.Key)) continue;
                        outNormals.Add(kv);
                    }

                    // 再保留旧卡未被替换的域（换新服装时，旧裙摆/服装 DBDE 被彻底丢弃，绝不覆写到新裙子上！）
                    for (int i = 0; i < bNormals.Count; i++)
                    {
                        KeyValuePair<string, byte[]> kv = bNormals[i];
                        int dom = ClassifyNormalBoneDomain(kv.Key, null, kv.Value);
                        bool replaced = (dom == 2 && takeClothesDb) || (dom == 3 && takeHairDb) || (dom == 1 && takeBodyDb);
                        if (replaced) continue;
                        if (!string.IsNullOrEmpty(kv.Key) && !seenPaths.Add(kv.Key)) continue;
                        outNormals.Add(kv);
                    }

                    if (outNormals.Count > 0)
                    {
                        byte[] packed = WriteDbdeNormalList(outNormals);
                        if (packed != null)
                        {
                            merged.data[nKey] = packed;
                            totalNormal += outNormals.Count;
                        }
                    }

                    // 2) AccessoryEdits{c} 按 accPlan 精确分离 服装饰品 / 头发饰品 并同步重映射槽号与跨套装克隆
                    string aKey = "AccessoryEdits" + c;
                    List<KeyValuePair<KeyValuePair<int, string>, byte[]>> outAcc =
                        new List<KeyValuePair<KeyValuePair<int, string>, byte[]>>();
                    HashSet<string> seenAccKeys = new HashSet<string>(StringComparer.Ordinal);

                    HashSet<int> bKeptSlots = null;
                    if (accPlan != null) accPlan.BeforeKeptByCoord.TryGetValue(c, out bKeptSlots);

                    int bSrcCoord = c;
                    if (accPlan != null && accPlan.BeforeHairCloneSource.ContainsKey(c))
                        bSrcCoord = accPlan.BeforeHairCloneSource[c];

                    List<KeyValuePair<KeyValuePair<int, string>, byte[]>> bAccs = ReadDbdeAccList(bData, "AccessoryEdits" + bSrcCoord);
                    for (int i = 0; i < bAccs.Count; i++)
                    {
                        KeyValuePair<KeyValuePair<int, string>, byte[]> kv = bAccs[i];
                        int slot = kv.Key.Key;
                        bool keep = (!takeClothesAcc && !takeHairAcc) || (bKeptSlots != null && bKeptSlots.Contains(slot));
                        if (!keep) continue;
                        string dedup = slot + "|" + (kv.Key.Value ?? "");
                        if (seenAccKeys.Add(dedup)) outAcc.Add(kv);
                    }

                    if (takeClothesAcc || takeHairAcc)
                    {
                        HashSet<int> sTakenSlots = null;
                        Dictionary<int, int> sRemap = null;
                        if (accPlan != null)
                        {
                            accPlan.SrcTakenByCoord.TryGetValue(c, out sTakenSlots);
                            accPlan.SrcRemapByCoord.TryGetValue(c, out sRemap);
                        }
                        int sSrcCoord = c;
                        if (accPlan != null && accPlan.SrcHairCloneSource.ContainsKey(c))
                            sSrcCoord = accPlan.SrcHairCloneSource[c];

                        List<KeyValuePair<KeyValuePair<int, string>, byte[]>> sAccs = ReadDbdeAccList(sData, "AccessoryEdits" + sSrcCoord);
                        for (int i = 0; i < sAccs.Count; i++)
                        {
                            KeyValuePair<KeyValuePair<int, string>, byte[]> kv = sAccs[i];
                            int slot = kv.Key.Key;
                            bool take = (takeClothesAcc && takeHairAcc && sTakenSlots == null)
                                || (sTakenSlots != null && sTakenSlots.Contains(slot));
                            if (!take) continue;
                            int dstSlot = slot;
                            if (sRemap != null && sRemap.ContainsKey(slot)) dstSlot = sRemap[slot];
                            string dedup = dstSlot + "|" + (kv.Key.Value ?? "");
                            if (!seenAccKeys.Add(dedup)) continue;
                            outAcc.Add(new KeyValuePair<KeyValuePair<int, string>, byte[]>(
                                new KeyValuePair<int, string>(dstSlot, kv.Key.Value), kv.Value));
                        }
                    }

                    if (outAcc.Count > 0)
                    {
                        byte[] packed = WriteDbdeAccList(outAcc);
                        if (packed != null)
                        {
                            merged.data[aKey] = packed;
                            totalAcc += outAcc.Count;
                        }
                    }
                }

                if (merged.data.Count == 0)
                    ExtendedSave.SetExtendedDataById(before, DbdeId, null);
                else
                    ExtendedSave.SetExtendedDataById(before, DbdeId, merged);

                Plugin.Log.LogInfo("DBDE merged (chara): cloth=" + takeClothesDb + " body=" + takeBodyDb
                    + " hair=" + takeHairDb + " cAcc=" + takeClothesAcc + " hAcc=" + takeHairAcc
                    + " normal=" + totalNormal + " acc=" + totalAcc);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("MergeCharacterDbde failed: " + e.Message);
            }
        }

        private static void MergeCharacterDbe(
            ChaFileControl before,
            ChaFileControl src,
            bool takeClothesAcc,
            bool takeHairAcc,
            int targetCoordCount,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            if (_dbeItemType == null) return;
            try
            {
                PluginData bData = ExtendedSave.GetExtendedDataById(before, DbeId);
                PluginData sData = ExtendedSave.GetExtendedDataById(src, DbeId);
                if (bData == null && sData == null) return;

                IList bList = ReadDbeList(bData);
                IList sList = ReadDbeList(sData);
                Type listType = typeof(List<>).MakeGenericType(_dbeItemType);
                IList outList = Activator.CreateInstance(listType) as IList;
                if (outList == null) return;

                int count = Math.Max(GameCompat.DefaultCoordCount, targetCoordCount);
                for (int c = 0; c < count; c++)
                {
                    HashSet<int> bKeptSlots = null;
                    if (accPlan != null) accPlan.BeforeKeptByCoord.TryGetValue(c, out bKeptSlots);
                    int bSrcCoord = (accPlan != null && accPlan.BeforeHairCloneSource.ContainsKey(c))
                        ? accPlan.BeforeHairCloneSource[c] : c;

                    if (bList != null)
                    {
                        for (int i = 0; i < bList.Count; i++)
                        {
                            object item = bList[i];
                            if (item == null) continue;
                            if (GetIntFieldOrProp(item, "CoordinateIndex", -1) != bSrcCoord) continue;
                            int slot = GetIntFieldOrProp(item, "Slot", -1);
                            bool keep = (!takeClothesAcc && !takeHairAcc) || (bKeptSlots != null && bKeptSlots.Contains(slot));
                            if (!keep) continue;
                            if (bSrcCoord != c)
                            {
                                object clone = ShallowClone(item);
                                SetIntFieldOrProp(clone, "CoordinateIndex", c);
                                outList.Add(clone);
                            }
                            else
                            {
                                outList.Add(item);
                            }
                        }
                    }

                    if ((takeClothesAcc || takeHairAcc) && sList != null)
                    {
                        HashSet<int> sTakenSlots = null;
                        Dictionary<int, int> sRemap = null;
                        if (accPlan != null)
                        {
                            accPlan.SrcTakenByCoord.TryGetValue(c, out sTakenSlots);
                            accPlan.SrcRemapByCoord.TryGetValue(c, out sRemap);
                        }
                        int sSrcCoord = (accPlan != null && accPlan.SrcHairCloneSource.ContainsKey(c))
                            ? accPlan.SrcHairCloneSource[c] : c;

                        for (int i = 0; i < sList.Count; i++)
                        {
                            object item = sList[i];
                            if (item == null) continue;
                            if (GetIntFieldOrProp(item, "CoordinateIndex", -1) != sSrcCoord) continue;
                            int slot = GetIntFieldOrProp(item, "Slot", -1);
                            bool take = (takeClothesAcc && takeHairAcc && sTakenSlots == null)
                                || (sTakenSlots != null && sTakenSlots.Contains(slot));
                            if (!take) continue;
                            int dstSlot = (sRemap != null && sRemap.ContainsKey(slot)) ? sRemap[slot] : slot;
                            if (sSrcCoord != c || dstSlot != slot)
                            {
                                object clone = ShallowClone(item);
                                SetIntFieldOrProp(clone, "CoordinateIndex", c);
                                SetIntFieldOrProp(clone, "Slot", dstSlot);
                                outList.Add(clone);
                            }
                            else
                            {
                                outList.Add(item);
                            }
                        }
                    }
                }

                if (outList.Count == 0)
                {
                    ExtendedSave.SetExtendedDataById(before, DbeId, null);
                }
                else
                {
                    byte[] packed = WriteDbeList(outList);
                    if (packed != null)
                    {
                        PluginData merged = new PluginData();
                        merged.version = sData != null ? sData.version : bData.version;
                        merged.data = new Dictionary<string, object>();
                        merged.data["AccessoryDynamicBoneData"] = packed;
                        ExtendedSave.SetExtendedDataById(before, DbeId, merged);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("MergeCharacterDbe failed: " + e.Message);
            }
        }

        // ------------------------------------------------------------ 服装卡实时 DBDE/DBE 快照、清理与合并（Studio & Maker）

        internal sealed class LiveCoordDbdeSnapshot
        {
            public int CoordIndex;
            public readonly List<KeyValuePair<string, byte[]>> KeptNormalEdits = new List<KeyValuePair<string, byte[]>>();
            public readonly List<KeyValuePair<KeyValuePair<int, string>, byte[]>> KeptAccEdits = new List<KeyValuePair<KeyValuePair<int, string>, byte[]>>();
            public readonly List<object> KeptDbeItems = new List<object>();
            public PluginData BeforeCoordDbe;
        }

        private static bool ExtractLiveEditInfo(object edit, out bool isAcc, out int accSlot, out string bonePath, out string primaryLoc)
        {
            isAcc = false;
            accSlot = -1;
            bonePath = null;
            primaryLoc = null;
            if (edit == null) return false;
            try
            {
                object reId = _dbdeEditReIdField != null ? _dbdeEditReIdField.GetValue(edit) : null;
                primaryLoc = _dbdeEditPrimaryLocProp != null ? _dbdeEditPrimaryLocProp.GetValue(edit, null) as string : null;
                if (reId is string)
                {
                    bonePath = (string)reId;
                    return true;
                }
                if (reId is KeyValuePair<int, string>)
                {
                    KeyValuePair<int, string> kv = (KeyValuePair<int, string>)reId;
                    isAcc = true;
                    accSlot = kv.Key;
                    bonePath = kv.Value;
                    return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 在服装卡读取之前调用：
        /// 1) 快照活体角色当前套装中“将保留”的服装与饰品 DBDE / DBE 条目；
        /// 2) 立刻从内存 DBDECharaController.DistributionEdits[curCoord] 中移除“将被替换”的服装与饰品条目，
        ///    彻底阻断 DBDEHooks.ChangeClothsBotPostfix -> ClothesChanged 把旧裙子参数覆写到新裙子上，
        ///    并彻底解决新服装卡不含 DBDE 数据时 OnCoordinateBeingLoaded 直接 return 遗留旧裙参数的问题！
        /// </summary>
        internal static LiveCoordDbdeSnapshot SnapshotAndPruneLiveCoordinateDbde(
            ChaControl ctrl,
            ChaFileCoordinate current,
            bool takeClothes,
            bool takeClothesBone,
            bool[] loadKinds,
            bool takeClothesAcc,
            bool takeHairAcc,
            HashSet<int> keptAccSlots)
        {
            LiveCoordDbdeSnapshot snap = new LiveCoordDbdeSnapshot();
            if (ctrl == null) return snap;
            EnsureReflection();

            int curCoord = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;
            snap.CoordIndex = curCoord;
            if (current != null)
                snap.BeforeCoordDbe = ExtendedSave.GetExtendedDataById(current, DbeId);

            bool replaceClothesAny = takeClothes || takeClothesBone;
            bool replaceAccAny = takeClothesAcc || takeHairAcc;

            // 1) 快照并清理内存 DBDECharaController.DistributionEdits[curCoord]
            try
            {
                Component dbdeCtrl = _dbdeCtrlType != null ? ctrl.GetComponent(_dbdeCtrlType) : null;
                if (dbdeCtrl != null && _dbdeEditsField != null)
                {
                    IDictionary editsMap = _dbdeEditsField.GetValue(dbdeCtrl) as IDictionary;
                    if (editsMap != null && editsMap.Contains(curCoord))
                    {
                        IList list = editsMap[curCoord] as IList;
                        if (list != null && list.Count > 0)
                        {
                            int pruned = 0;
                            for (int i = list.Count - 1; i >= 0; i--)
                            {
                                object edit = list[i];
                                bool isAcc;
                                int slot;
                                string bonePath;
                                string primaryLoc;
                                if (!ExtractLiveEditInfo(edit, out isAcc, out slot, out bonePath, out primaryLoc))
                                    continue;

                                if (isAcc)
                                {
                                    bool keepAcc = !replaceAccAny || (keptAccSlots != null && keptAccSlots.Contains(slot));
                                    if (keepAcc)
                                    {
                                        byte[] ser = _dbdeEditSerialiseMethod != null
                                            ? _dbdeEditSerialiseMethod.Invoke(edit, null) as byte[] : null;
                                        if (ser != null)
                                            snap.KeptAccEdits.Add(new KeyValuePair<KeyValuePair<int, string>, byte[]>(
                                                new KeyValuePair<int, string>(slot, bonePath ?? ""), ser));
                                    }
                                    else
                                    {
                                        list.RemoveAt(i);
                                        pruned++;
                                    }
                                }
                                else
                                {
                                    int dom = ClassifyNormalBoneDomain(bonePath, primaryLoc, null);
                                    if (dom != 2) continue; // 身体/头发骨保持原位不动

                                    int kindIdx = DetectClothesKindFromTextOrBytes(primaryLoc, null);
                                    bool replaced = IsClothesKindReplaced(kindIdx, replaceClothesAny, loadKinds);
                                    if (!replaced)
                                    {
                                        byte[] ser = _dbdeEditSerialiseMethod != null
                                            ? _dbdeEditSerialiseMethod.Invoke(edit, null) as byte[] : null;
                                        if (ser != null)
                                            snap.KeptNormalEdits.Add(new KeyValuePair<string, byte[]>(bonePath ?? "", ser));
                                    }
                                    else
                                    {
                                        list.RemoveAt(i);
                                        pruned++;
                                    }
                                }
                            }
                            if (pruned > 0)
                                Plugin.Log.LogDebug("DBDE live pruned before coord load: coord=" + curCoord + " pruned=" + pruned);
                        }
                    }

                    // 同时清空当前套装尚未加载的延迟队列，防止 Update() 延迟触发旧数据
                    if (_dbdeNotLoadedField != null)
                    {
                        IDictionary notLoaded = _dbdeNotLoadedField.GetValue(dbdeCtrl) as IDictionary;
                        if (notLoaded != null && notLoaded.Contains(curCoord))
                            notLoaded.Remove(curCoord);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SnapshotAndPruneLiveCoordinateDbde DBDE: " + e.Message);
            }

            // 2) 快照内存 DBE（KK_Plugins.DynamicBoneEditor）中保留的饰品条目
            try
            {
                Component dbeCtrl = _dbeCtrlType != null ? ctrl.GetComponent(_dbeCtrlType) : null;
                if (dbeCtrl != null && _dbeDataListField != null)
                {
                    IList dbeList = _dbeDataListField.GetValue(dbeCtrl) as IList;
                    if (dbeList != null)
                    {
                        for (int i = 0; i < dbeList.Count; i++)
                        {
                            object item = dbeList[i];
                            if (item == null) continue;
                            if (GetIntFieldOrProp(item, "CoordinateIndex", -1) != curCoord) continue;
                            int slot = GetIntFieldOrProp(item, "Slot", -1);
                            bool keepAcc = !replaceAccAny || (keptAccSlots != null && keptAccSlots.Contains(slot));
                            if (keepAcc) snap.KeptDbeItems.Add(ShallowClone(item));
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SnapshotAndPruneLiveCoordinateDbde DBE: " + e.Message);
            }

            return snap;
        }

        /// <summary>
        /// 服装卡全选直通（pureNative）专用：在 SaveUndoSnapshot 之后、原生 LoadClothesFile 之前，
        /// 清理当前套装内存中全部服装与饰品 DBDE 残留，防止 SaveUndoSnapshot 触发的 RefreshBoneList 污染新裙子。
        /// </summary>
        internal static void PruneLiveDbdeForFullCoordinateLoad(ChaControl ctrl)
        {
            SnapshotAndPruneLiveCoordinateDbde(ctrl, null, true, true, null, true, true, null);
        }

        /// <summary>
        /// 人物卡整卡重载（全选直通 / 部分读取 / 撤销 / Maker）前调用：
        /// 提前清空活体 DBDECharaController.DistributionEdits 与延迟队列并停掉残留协程，
        /// 彻底阻断 ChaControl.Reload -> ChangeClothesBot -> DBDEHooks.ChangeClothsBotPostfix -> ClothesChanged
        /// 在 KKAPI.OnReload 触发之前就把旧角色裙子参数覆写到新裙子上的致命竞态！
        /// </summary>
        internal static void ClearAllLiveDbdeBeforeCharaReload(ChaControl ctrl)
        {
            if (ctrl == null) return;
            EnsureReflection();
            if (_dbdeCtrlType == null) return;
            try
            {
                Component dbdeCtrl = ctrl.GetComponent(_dbdeCtrlType);
                if (dbdeCtrl == null) return;
                MonoBehaviour mb = dbdeCtrl as MonoBehaviour;
                if (mb != null) mb.StopAllCoroutines();
                if (_dbdeIsLoadingProp != null && _dbdeIsLoadingProp.CanWrite)
                    _dbdeIsLoadingProp.SetValue(dbdeCtrl, false, null);
                if (_dbdeEditsField != null)
                {
                    IDictionary edits = _dbdeEditsField.GetValue(dbdeCtrl) as IDictionary;
                    if (edits != null) edits.Clear();
                }
                if (_dbdeNotLoadedField != null)
                {
                    IDictionary notLoaded = _dbdeNotLoadedField.GetValue(dbdeCtrl) as IDictionary;
                    if (notLoaded != null) notLoaded.Clear();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("ClearAllLiveDbdeBeforeCharaReload: " + e.Message);
            }
        }

        /// <summary>
        /// 服装卡部分读取后、ReloadControllersForCoordinate 之前调用：
        /// 1) 终止中间态 LoadClothesFile 排队进来的未过滤 DBDE 协程并复原 IsLoading；
        /// 2) 再次清理内存中被替换类别的 DBDE 条目；
        /// 3) 将“原保留条目 + 新服装卡已勾选条目（含饰品槽号重映射）”精确写回 current 的 DBDE / DBE 扩展数据。
        /// </summary>
        internal static void FilterCoordinateDynamicBoneData(
            ChaControl ctrl,
            ChaFileCoordinate current,
            LiveCoordDbdeSnapshot snap,
            bool takeClothes,
            bool takeClothesBone,
            bool[] loadKinds,
            bool takeClothesAcc,
            bool takeHairAcc,
            HashSet<int> keptAccSlots,
            Dictionary<int, int> remappedSlots,
            bool stopPendingDbdeCoroutines)
        {
            if (ctrl == null || current == null) return;
            EnsureReflection();

            int curCoord = snap != null ? snap.CoordIndex : (ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0);
            bool replaceClothesAny = takeClothes || takeClothesBone;
            bool replaceAccAny = takeClothesAcc || takeHairAcc;

            // 1) 终止 Studio 中间态 LoadClothesFile 触发的未过滤 DBDE 协程，防止 1 帧后覆写回滚结果
            if (stopPendingDbdeCoroutines && _dbdeCtrlType != null)
            {
                try
                {
                    Component dbdeCtrl = ctrl.GetComponent(_dbdeCtrlType);
                    MonoBehaviour mb = dbdeCtrl as MonoBehaviour;
                    if (mb != null)
                    {
                        mb.StopAllCoroutines();
                        if (_dbdeIsLoadingProp != null && _dbdeIsLoadingProp.CanWrite)
                            _dbdeIsLoadingProp.SetValue(dbdeCtrl, false, null);
                    }
                }
                catch { }
            }

            // 2) 清理内存中被替换类别的 DBDE 残留条目（防止中间态 LoadClothesFile 重新写入）
            try
            {
                Component dbdeCtrl = _dbdeCtrlType != null ? ctrl.GetComponent(_dbdeCtrlType) : null;
                if (dbdeCtrl != null && _dbdeEditsField != null)
                {
                    IDictionary editsMap = _dbdeEditsField.GetValue(dbdeCtrl) as IDictionary;
                    if (editsMap != null && editsMap.Contains(curCoord))
                    {
                        IList list = editsMap[curCoord] as IList;
                        if (list != null)
                        {
                            for (int i = list.Count - 1; i >= 0; i--)
                            {
                                bool isAcc;
                                int slot;
                                string bonePath;
                                string primaryLoc;
                                if (!ExtractLiveEditInfo(list[i], out isAcc, out slot, out bonePath, out primaryLoc))
                                    continue;
                                if (isAcc)
                                {
                                    bool keepAcc = !replaceAccAny || (keptAccSlots != null && keptAccSlots.Contains(slot));
                                    if (!keepAcc) list.RemoveAt(i);
                                }
                                else
                                {
                                    int dom = ClassifyNormalBoneDomain(bonePath, primaryLoc, null);
                                    if (dom != 2) continue;
                                    int kindIdx = DetectClothesKindFromTextOrBytes(primaryLoc, null);
                                    if (IsClothesKindReplaced(kindIdx, replaceClothesAny, loadKinds))
                                        list.RemoveAt(i);
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            if (_mpDeser == null || _mpSer == null) return;

            // 3) 过滤合并 current 上的 org.njaecha.plugins.dbde（NormalEdits + AccessoryEdits）
            try
            {
                PluginData cardDbde = ExtendedSave.GetExtendedDataById(current, DbdeId);
                List<KeyValuePair<string, byte[]>> outNormals = new List<KeyValuePair<string, byte[]>>();
                HashSet<string> seenNormal = new HashSet<string>(StringComparer.Ordinal);

                // 先放入原角色保留的服装部位 DBDE
                if (snap != null)
                {
                    for (int i = 0; i < snap.KeptNormalEdits.Count; i++)
                    {
                        KeyValuePair<string, byte[]> kv = snap.KeptNormalEdits[i];
                        if (!string.IsNullOrEmpty(kv.Key) && seenNormal.Add(kv.Key))
                            outNormals.Add(kv);
                    }
                }
                // 再合入新服装卡被勾选替换部位的 DBDE（服装卡中不覆盖身体/头发）
                if (cardDbde != null && replaceClothesAny)
                {
                    List<KeyValuePair<string, byte[]>> cNormals = ReadDbdeNormalList(cardDbde, "NormalEdits");
                    for (int i = 0; i < cNormals.Count; i++)
                    {
                        KeyValuePair<string, byte[]> kv = cNormals[i];
                        int dom = ClassifyNormalBoneDomain(kv.Key, null, kv.Value);
                        if (dom != 2) continue;
                        int kindIdx = DetectClothesKindFromTextOrBytes(null, kv.Value);
                        if (!IsClothesKindReplaced(kindIdx, replaceClothesAny, loadKinds)) continue;
                        if (!string.IsNullOrEmpty(kv.Key) && seenNormal.Add(kv.Key))
                            outNormals.Add(kv);
                    }
                }

                List<KeyValuePair<KeyValuePair<int, string>, byte[]>> outAcc =
                    new List<KeyValuePair<KeyValuePair<int, string>, byte[]>>();
                HashSet<string> seenAcc = new HashSet<string>(StringComparer.Ordinal);

                // 先放入原角色保留的饰品 DBDE
                if (snap != null)
                {
                    for (int i = 0; i < snap.KeptAccEdits.Count; i++)
                    {
                        KeyValuePair<KeyValuePair<int, string>, byte[]> kv = snap.KeptAccEdits[i];
                        string dedup = kv.Key.Key + "|" + (kv.Key.Value ?? "");
                        if (seenAcc.Add(dedup)) outAcc.Add(kv);
                    }
                }
                // 再合入新服装卡饰品 DBDE（并同步槽位重映射）
                if (cardDbde != null && replaceAccAny)
                {
                    List<KeyValuePair<KeyValuePair<int, string>, byte[]>> cAccs = ReadDbdeAccList(cardDbde, "AccessoryEdits");
                    for (int i = 0; i < cAccs.Count; i++)
                    {
                        KeyValuePair<KeyValuePair<int, string>, byte[]> kv = cAccs[i];
                        int srcSlot = kv.Key.Key;
                        int dstSlot = (remappedSlots != null && remappedSlots.ContainsKey(srcSlot))
                            ? remappedSlots[srcSlot] : srcSlot;
                        // 若目标槽位已被保留的旧饰品占住，或合并后为空槽，则该新卡饰品属于被过滤掉的类别，跳过
                        if (keptAccSlots != null && keptAccSlots.Contains(dstSlot)) continue;
                        if (current.accessory != null && current.accessory.parts != null
                            && (dstSlot < 0 || dstSlot >= current.accessory.parts.Length
                                || AccessoryMerger.IsEmptyAccessory(current.accessory.parts[dstSlot])))
                            continue;
                        string dedup = dstSlot + "|" + (kv.Key.Value ?? "");
                        if (!seenAcc.Add(dedup)) continue;
                        outAcc.Add(new KeyValuePair<KeyValuePair<int, string>, byte[]>(
                            new KeyValuePair<int, string>(dstSlot, kv.Key.Value), kv.Value));
                    }
                }

                if (outNormals.Count == 0 && outAcc.Count == 0)
                {
                    ExtendedSave.SetExtendedDataById(current, DbdeId, null);
                }
                else
                {
                    PluginData merged = new PluginData();
                    merged.version = cardDbde != null ? cardDbde.version : 0;
                    merged.data = new Dictionary<string, object>();
                    if (outNormals.Count > 0)
                    {
                        byte[] p = WriteDbdeNormalList(outNormals);
                        if (p != null) merged.data["NormalEdits"] = p;
                    }
                    if (outAcc.Count > 0)
                    {
                        byte[] p = WriteDbdeAccList(outAcc);
                        if (p != null) merged.data["AccessoryEdits"] = p;
                    }
                    ExtendedSave.SetExtendedDataById(current, DbdeId, merged.data.Count > 0 ? merged : null);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("FilterCoordinateDynamicBoneData DBDE: " + e.Message);
            }

            // 4) 过滤合并 current 上的 DBE（AccessoryDynamicBoneData）并同步清理活体残留
            if (_dbeItemType != null)
            {
                try
                {
                    PluginData cardDbe = ExtendedSave.GetExtendedDataById(current, DbeId);
                    Type listType = typeof(List<>).MakeGenericType(_dbeItemType);
                    IList outList = Activator.CreateInstance(listType) as IList;
                    if (outList != null)
                    {
                        if (snap != null && snap.KeptDbeItems.Count > 0)
                        {
                            for (int i = 0; i < snap.KeptDbeItems.Count; i++)
                                outList.Add(snap.KeptDbeItems[i]);
                        }
                        else if (snap != null && snap.BeforeCoordDbe != null)
                        {
                            IList bList = ReadDbeList(snap.BeforeCoordDbe);
                            if (bList != null)
                            {
                                for (int i = 0; i < bList.Count; i++)
                                {
                                    int slot = GetIntFieldOrProp(bList[i], "Slot", -1);
                                    if (!replaceAccAny || (keptAccSlots != null && keptAccSlots.Contains(slot)))
                                        outList.Add(bList[i]);
                                }
                            }
                        }

                        if (cardDbe != null && replaceAccAny)
                        {
                            IList cList = ReadDbeList(cardDbe);
                            if (cList != null)
                            {
                                for (int i = 0; i < cList.Count; i++)
                                {
                                    object item = cList[i];
                                    if (item == null) continue;
                                    int srcSlot = GetIntFieldOrProp(item, "Slot", -1);
                                    int dstSlot = (remappedSlots != null && remappedSlots.ContainsKey(srcSlot))
                                        ? remappedSlots[srcSlot] : srcSlot;
                                    if (keptAccSlots != null && keptAccSlots.Contains(dstSlot)) continue;
                                    if (current.accessory != null && current.accessory.parts != null
                                        && (dstSlot < 0 || dstSlot >= current.accessory.parts.Length
                                            || AccessoryMerger.IsEmptyAccessory(current.accessory.parts[dstSlot])))
                                        continue;
                                    if (dstSlot != srcSlot)
                                    {
                                        object clone = ShallowClone(item);
                                        SetIntFieldOrProp(clone, "Slot", dstSlot);
                                        outList.Add(clone);
                                    }
                                    else
                                    {
                                        outList.Add(item);
                                    }
                                }
                            }
                        }

                        if (outList.Count == 0)
                        {
                            ExtendedSave.SetExtendedDataById(current, DbeId, null);
                            // 活体 DBE 清理当前套装的旧饰品条目
                            Component dbeCtrl = _dbeCtrlType != null ? ctrl.GetComponent(_dbeCtrlType) : null;
                            if (dbeCtrl != null && _dbeDataListField != null)
                            {
                                IList liveList = _dbeDataListField.GetValue(dbeCtrl) as IList;
                                if (liveList != null)
                                {
                                    for (int i = liveList.Count - 1; i >= 0; i--)
                                    {
                                        if (GetIntFieldOrProp(liveList[i], "CoordinateIndex", -1) != curCoord) continue;
                                        int slot = GetIntFieldOrProp(liveList[i], "Slot", -1);
                                        if (replaceAccAny && (keptAccSlots == null || !keptAccSlots.Contains(slot)))
                                            liveList.RemoveAt(i);
                                    }
                                }
                            }
                        }
                        else
                        {
                            byte[] packed = WriteDbeList(outList);
                            if (packed != null)
                            {
                                PluginData merged = new PluginData();
                                merged.version = cardDbe != null ? cardDbe.version : 0;
                                merged.data = new Dictionary<string, object>();
                                merged.data["AccessoryDynamicBoneData"] = packed;
                                ExtendedSave.SetExtendedDataById(current, DbeId, merged);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("FilterCoordinateDynamicBoneData DBE: " + e.Message);
                }
            }
        }
    }
}
