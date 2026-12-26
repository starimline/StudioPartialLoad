using System;
using System.Collections.Generic;
using System.Reflection;
using System.Xml;
using ExtensibleSaveFormat;
using HarmonyLib;

namespace StudioPartialLoad
{
    internal static class AccessoryMerger
    {
        /// <summary>P0 #3 修复：Koikatsu 中 type==120 (ao_none) 才是真正空槽；id==0 可能是合法饰品。</summary>
        internal static bool IsEmptyAccessory(ChaFileAccessory.PartsInfo p)
        {
            return p == null || p.type == 120 || p.type == 0;
        }

        internal static ChaFileAccessory.PartsInfo ClonePartsInfo(ChaFileAccessory.PartsInfo src)
        {
            ChaFileAccessory.PartsInfo dst = new ChaFileAccessory.PartsInfo();
            CopyPartsInfoInto(src, dst);
            return dst;
        }

        internal static void CopyPartsInfoInto(ChaFileAccessory.PartsInfo src, ChaFileAccessory.PartsInfo dst)
        {
            if (dst == null) return;
            dst.MemberInit();
            if (src == null) return;
            dst.type = src.type;
            dst.id = src.id;
            dst.parentKey = src.parentKey ?? string.Empty;
            if (src.addMove != null && dst.addMove != null)
            {
                int r0 = Math.Min(src.addMove.GetLength(0), dst.addMove.GetLength(0));
                int r1 = Math.Min(src.addMove.GetLength(1), dst.addMove.GetLength(1));
                for (int a = 0; a < r0; a++)
                    for (int b = 0; b < r1; b++)
                        dst.addMove[a, b] = src.addMove[a, b];
            }
            if (src.color != null && dst.color != null)
            {
                int cLen = Math.Min(src.color.Length, dst.color.Length);
                for (int c = 0; c < cLen; c++) dst.color[c] = src.color[c];
            }
            dst.hideCategory = src.hideCategory;
            dst.noShake = src.noShake;
            dst.partsOfHead = src.partsOfHead;
        }

        /// <summary>
        /// 判断 parentKey 是否属于游戏原生 ChaAccessoryDefine.CheckPartsOfHead 范围（AccessoryParentKey 1..14）：
        /// 含 hair / head / face / ear / eye / a_n_megane / a_n_nose / a_n_mouth。
        /// 避免 v0.11.2 离屏读卡时因未经过 ChangeAccessoryParent 导致 partsOfHead==false 而漏判眼镜/鼻饰/口饰，
        /// 并在下次读取时被活体 partsOfHead==true 反向永久锁死。
        /// </summary>
        internal static bool IsHeadParentKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            string k = key.ToLowerInvariant();
            if (k.IndexOf("hair") >= 0) return true;
            if (k.StartsWith("a_n_head")) return true;
            if (k.StartsWith("a_n_face")) return true;
            if (k.StartsWith("a_n_ear")) return true;
            if (k.StartsWith("a_n_eye")) return true;
            if (k.StartsWith("a_n_megane")) return true;
            if (k.StartsWith("a_n_nose")) return true;
            if (k.StartsWith("a_n_mouth")) return true;
            return false;
        }

        internal static bool IsHairOrHead(ChaFileAccessory.PartsInfo p)
        {
            if (IsEmptyAccessory(p)) return false;
            if (p.type == 121) return true; // ao_hair (头发饰品)
            if (p.partsOfHead) return true;
            return IsHeadParentKey(p.parentKey);
        }

        internal static bool IsEmptyAccessoryXml(XmlNode node)
        {
            if (node == null || node.Attributes == null) return true;
            XmlAttribute t = node.Attributes["type"];
            if (t == null || string.IsNullOrEmpty(t.Value)) return true;
            return t.Value == "120" || t.Value == "0";
        }

        internal static bool IsHairOrHeadXml(XmlNode node)
        {
            if (IsEmptyAccessoryXml(node)) return false;
            XmlAttribute t = node.Attributes["type"];
            if (t != null && t.Value == "121") return true;
            XmlAttribute pk = node.Attributes["parentKey"];
            return IsHeadParentKey(pk != null ? pk.Value : null);
        }

        private static int FindFreeSlot(List<ChaFileAccessory.PartsInfo> result, HashSet<int> locks, HashSet<int> keep, int startIndex)
        {
            for (int j = startIndex; j < result.Count; j++)
            {
                if (locks != null && locks.Contains(j)) continue;
                if (keep != null && keep.Contains(j)) continue;
                if (IsEmptyAccessory(result[j])) return j;
            }
            return -1;
        }

        /// <summary>
        /// v4.4.0：服装卡读取前预计算“必须原位保留的旧饰品槽位集合”，供 MaterialEditBridge.ExtSaveBefore 精确捕获材质。
        /// </summary>
        internal static HashSet<int> ComputeCoordinateKeptSlots(
            ChaFileAccessory.PartsInfo[] before,
            bool takeClothesAcc,
            bool takeHairAcc,
            HashSet<int> manualKeepSlots,
            bool keepAllSlots,
            bool appendMode)
        {
            HashSet<int> kept = new HashSet<int>();
            if (before == null) return kept;
            for (int i = 0; i < before.Length; i++)
            {
                ChaFileAccessory.PartsInfo p = before[i];
                if (IsEmptyAccessory(p)) continue;
                if (keepAllSlots || appendMode || (manualKeepSlots != null && manualKeepSlots.Contains(i)))
                {
                    kept.Add(i);
                    continue;
                }
                bool isHair = IsHairOrHead(p);
                if ((isHair && !takeHairAcc) || (!isHair && !takeClothesAcc))
                    kept.Add(i);
            }
            return kept;
        }

        /// <summary>
        /// v0.11.2：预计算“新服装卡中真正被采纳的源饰品槽位集合”，供 MaterialEditBridge 与 HAC 在重映射前精准剥离未勾选的新卡饰品。
        /// </summary>
        internal static HashSet<int> ComputeCoordinateTakenSrcSlots(
            ChaFileAccessory.PartsInfo[] card,
            bool takeClothesAcc,
            bool takeHairAcc,
            HashSet<int> manualKeepSlots,
            bool keepAllSlots,
            bool appendMode)
        {
            HashSet<int> taken = new HashSet<int>();
            if (card == null || keepAllSlots || (!takeClothesAcc && !takeHairAcc)) return taken;
            for (int i = 0; i < card.Length; i++)
            {
                ChaFileAccessory.PartsInfo p = card[i];
                if (IsEmptyAccessory(p)) continue;
                bool isHair = IsHairOrHead(p);
                bool takeThis = isHair ? takeHairAcc : takeClothesAcc;
                if (!takeThis) continue;
                if (!appendMode && manualKeepSlots != null && manualKeepSlots.Contains(i)) continue;
                taken.Add(i);
            }
            return taken;
        }

        /// <summary>
        /// v4.4.0：统一的服装卡饰品合并器（与人物卡完全同构，彻底拆开 服装饰品 / 头发饰品，并支持真正的 追加到空槽 模式）：
        /// - keepAllSlots 或 (!takeClothesAcc && !takeHairAcc)：原样保留全部旧饰品；
        /// - appendMode=true（追加模式）：原位保留当前全部已有饰品，将新卡勾选类别的饰品放入空槽（不足自动扩容）；
        /// - appendMode=false（覆盖模式）：原位保留未勾选类别（如不勾头发饰品时自动保发饰）及细分列表手动取消勾选的槽位，
        ///   新卡勾选类别的饰品尽量原位写入，若与保留槽冲突则顺位找空槽（不足自动扩容），全部记录 remappedSlots 同步给 MaterialEditBridge。
        /// </summary>
        internal static ChaFileAccessory.PartsInfo[] MergeCoordinateAccessories(
            ChaFileAccessory.PartsInfo[] before,
            ChaFileAccessory.PartsInfo[] card,
            bool takeClothesAcc,
            bool takeHairAcc,
            HashSet<int> manualKeepSlots,
            bool keepAllSlots,
            bool appendMode,
            out Dictionary<int, int> remappedSlots)
        {
            remappedSlots = new Dictionary<int, int>();
            int beforeLen = before != null ? before.Length : 0;
            int cardLen = card != null ? card.Length : 0;
            int len = Math.Max(20, Math.Max(beforeLen, cardLen));

            if (keepAllSlots || (!takeClothesAcc && !takeHairAcc))
            {
                if (before != null) return before;
                ChaFileAccessory.PartsInfo[] empty = new ChaFileAccessory.PartsInfo[len];
                for (int i = 0; i < len; i++) empty[i] = new ChaFileAccessory.PartsInfo();
                return empty;
            }

            List<ChaFileAccessory.PartsInfo> result = new List<ChaFileAccessory.PartsInfo>(len + 8);
            for (int i = 0; i < len; i++) result.Add(new ChaFileAccessory.PartsInfo());

            HashSet<int> keptSet = ComputeCoordinateKeptSlots(
                before, takeClothesAcc, takeHairAcc, manualKeepSlots, keepAllSlots, appendMode);

            // 1) 先放置必须保留的旧饰品（原地不动，零槽号偏移）
            if (before != null)
            {
                for (int i = 0; i < before.Length && i < result.Count; i++)
                {
                    if (keptSet.Contains(i) && before[i] != null)
                        result[i] = before[i];
                }
            }

            // 2) 再放置新卡需要读取的饰品：优先原位，撞槽顺位找空槽（appendMode 下所有旧非空槽均在 keptSet 中）
            if (card != null)
            {
                List<int> deferred = new List<int>();
                for (int i = 0; i < card.Length; i++)
                {
                    ChaFileAccessory.PartsInfo p = card[i];
                    if (IsEmptyAccessory(p)) continue;
                    bool isHair = IsHairOrHead(p);
                    bool takeThis = isHair ? takeHairAcc : takeClothesAcc;
                    if (!takeThis) continue;
                    if (!appendMode && manualKeepSlots != null && manualKeepSlots.Contains(i)) continue;

                    if (i < result.Count && !keptSet.Contains(i) && IsEmptyAccessory(result[i]))
                    {
                        result[i] = p;
                    }
                    else
                    {
                        deferred.Add(i);
                    }
                }

                for (int d = 0; d < deferred.Count; d++)
                {
                    int srcIdx = deferred[d];
                    int free = FindFreeSlot(result, keptSet, null, appendMode ? 0 : srcIdx + 1);
                    if (free < 0 && !appendMode) free = FindFreeSlot(result, keptSet, null, 0);
                    if (free < 0)
                    {
                        result.Add(new ChaFileAccessory.PartsInfo());
                        free = result.Count - 1;
                    }
                    result[free] = card[srcIdx];
                    if (free != srcIdx) remappedSlots[srcIdx] = free;
                }
            }

            // 覆盖模式下裁掉尾部全空槽（最少保留 20 槽），避免前一套多槽服装卡残留空槽膨胀 showAccessory
            if (!appendMode)
            {
                int lastNonEmpty = result.Count - 1;
                while (lastNonEmpty >= 20 && IsEmptyAccessory(result[lastNonEmpty])) lastNonEmpty--;
                if (lastNonEmpty + 1 < result.Count)
                    result.RemoveRange(lastNonEmpty + 1, result.Count - (lastNonEmpty + 1));
            }

            return result.ToArray();
        }

        internal const string MoreOutfitsId = "com.deathweasel.bepinex.moreoutfits";
        internal const string ClothingUnlockerId = "com.deathweasel.bepinex.clothingunlocker";

        /// <summary>人物卡“服装饰品 / 头发饰品”分离合并结果（跨全部服装槽 0..N 含 MoreOutfits 及 20+ 扩展槽），供 MaterialEditor &amp; HairAccessoryCustomizer 同步槽号与克隆。</summary>
        internal sealed class CharacterAccMergePlan
        {
            public bool TakeClothesAcc;
            public bool TakeHairAcc;
            public int TargetCoordCount;
            public readonly Dictionary<int, HashSet<int>> BeforeKeptByCoord = new Dictionary<int, HashSet<int>>();
            public readonly Dictionary<int, HashSet<int>> SrcTakenByCoord = new Dictionary<int, HashSet<int>>();
            public readonly Dictionary<int, Dictionary<int, int>> SrcRemapByCoord = new Dictionary<int, Dictionary<int, int>>();
            /// <summary>当旧角色因 MoreOutfits 扩容（如 7→11）且保留发饰时，记录新增套装 k 从旧角色哪一套克隆发饰。</summary>
            public readonly Dictionary<int, int> BeforeHairCloneSource = new Dictionary<int, int>();
            /// <summary>当旧角色套装数多于新卡（如 11 vs 7）且读取发饰时，记录额外套装 k 从新卡哪一套克隆发饰。</summary>
            public readonly Dictionary<int, int> SrcHairCloneSource = new Dictionary<int, int>();

            public HashSet<int> GetBeforeKept(int coordIdx)
            {
                HashSet<int> s;
                if (!BeforeKeptByCoord.TryGetValue(coordIdx, out s)) { s = new HashSet<int>(); BeforeKeptByCoord[coordIdx] = s; }
                return s;
            }

            public HashSet<int> GetSrcTaken(int coordIdx)
            {
                HashSet<int> s;
                if (!SrcTakenByCoord.TryGetValue(coordIdx, out s)) { s = new HashSet<int>(); SrcTakenByCoord[coordIdx] = s; }
                return s;
            }

            public Dictionary<int, int> GetSrcRemap(int coordIdx)
            {
                Dictionary<int, int> d;
                if (!SrcRemapByCoord.TryGetValue(coordIdx, out d)) { d = new Dictionary<int, int>(); SrcRemapByCoord[coordIdx] = d; }
                return d;
            }
        }

        private static ChaFileCoordinate CloneCoordinate(ChaFileCoordinate src)
        {
            ChaFileCoordinate copy = new ChaFileCoordinate();
            if (src == null) return copy;
            try
            {
                byte[] bytes = src.SaveBytes();
                if (bytes != null && bytes.Length > 0) copy.LoadBytes(bytes, copy.loadVersion);
            }
            catch
            {
                if (src.clothes != null) copy.clothes = src.clothes;
                if (src.accessory != null) copy.accessory = src.accessory;
            }
            return copy;
        }

        /// <summary>
        /// v0.9.0 人物卡服装与饰品按“服装本体 / 服装饰品 / 头发饰品”精确分离合并（完整兼容 KK_MoreOutfits 额外套装 7..N 与 moreAccessories 20+ 槽）：
        /// - takeClothes=true 时，套装总数与 MoreOutfits 套装名按新卡对齐（7→11 自动扩容，11→7 自动裁剪）；
        ///   若同时不读发饰（如「仅换装」），自动将旧角色现有发饰克隆到新增的 7..N 额外套装；
        /// - takeClothes=false 时，保留旧角色全部额外套装与套装名；
        ///   若同时读取发饰（如「仅换发」），自动将新卡发饰同步覆盖到旧角色全部 0..N 套装（含 7..N 额外套装）。
        /// </summary>
        internal static CharacterAccMergePlan MergeCharacterClothesAndAccessories(
            ChaFileControl before,
            ChaFileControl src,
            bool takeClothes,
            bool takeClothesAcc,
            bool takeHairAcc,
            int activeCoordIdx,
            HashSet<int> manualLocks,
            bool replaceMode)
        {
            CharacterAccMergePlan plan = new CharacterAccMergePlan();
            plan.TakeClothesAcc = takeClothesAcc;
            plan.TakeHairAcc = takeHairAcc;
            if (before == null || src == null || before.coordinate == null || src.coordinate == null)
                return plan;

            int bCount = before.coordinate.Length;
            int sCount = src.coordinate.Length;
            if (bCount <= 0 || sCount <= 0) return plan;

            int targetCount = takeClothes ? sCount : bCount;
            plan.TargetCoordCount = targetCount;

            int beforeHairTpl = (activeCoordIdx >= 0 && activeCoordIdx < bCount) ? activeCoordIdx : 0;
            int srcHairTpl = (activeCoordIdx >= 0 && activeCoordIdx < sCount) ? activeCoordIdx : 0;

            // 1) 同步 MoreOutfits 套装名称与 ClothingUnlocker（跟随服装本体）
            if (takeClothes)
            {
                ExtendedSave.SetExtendedDataById(before, MoreOutfitsId, ExtendedSave.GetExtendedDataById(src, MoreOutfitsId));
                ExtendedSave.SetExtendedDataById(before, ClothingUnlockerId, ExtendedSave.GetExtendedDataById(src, ClothingUnlockerId));
            }

            // 2) 若服装本体和两类饰品都不取：原样保留 before 全部套装
            if (!takeClothes && !takeClothesAcc && !takeHairAcc)
                return plan;

            bool hasManualLocks = !replaceMode && manualLocks != null && manualLocks.Count > 0;

            // 3) 若服装本体 + 两类饰品全取且无锁：整组采用 src 全部套装（含全部 MoreOutfits 与 moreAccessories）
            if (takeClothes && takeClothesAcc && takeHairAcc && !hasManualLocks)
            {
                ChaFileCoordinate[] full = new ChaFileCoordinate[sCount];
                for (int k = 0; k < sCount; k++) full[k] = src.coordinate[k];
                before.coordinate = full;
                ExtendedSave.SetExtendedDataById(before, "moreAccessories", ExtendedSave.GetExtendedDataById(src, "moreAccessories"));
                return plan;
            }

            // 4) 逐套构建 targetCount 套服装（支持 7→11 扩容、11→7 裁剪、以及 11 vs 7 发饰全套装传播）
            ChaFileCoordinate[] origBeforeCoords = before.coordinate;
            ChaFileCoordinate[] outCoords = new ChaFileCoordinate[targetCount];

            for (int k = 0; k < targetCount; k++)
            {
                ChaFileCoordinate baseCoord;
                if (takeClothes)
                {
                    baseCoord = CloneCoordinate(src.coordinate[k]);
                }
                else
                {
                    baseCoord = origBeforeCoords[k] != null ? origBeforeCoords[k] : new ChaFileCoordinate();
                }

                // 决定本套装的旧饰品来源与新卡饰品来源
                bool bFromClone = (k >= bCount);
                ChaFileCoordinate bAccSource = bFromClone
                    ? CloneCoordinate(origBeforeCoords[beforeHairTpl])
                    : origBeforeCoords[k];

                bool sFromClone = (k >= sCount);
                ChaFileCoordinate sAccSource = sFromClone
                    ? CloneCoordinate(src.coordinate[srcHairTpl])
                    : src.coordinate[k];

                ChaFileAccessory.PartsInfo[] bParts = (bAccSource != null && bAccSource.accessory != null) ? bAccSource.accessory.parts : null;
                ChaFileAccessory.PartsInfo[] sParts = (sAccSource != null && sAccSource.accessory != null) ? sAccSource.accessory.parts : null;
                int bLen = bParts != null ? bParts.Length : 0;
                int sLen = sParts != null ? sParts.Length : 0;
                int len = Math.Max(20, Math.Max(bLen, sLen));

                List<ChaFileAccessory.PartsInfo> merged = new List<ChaFileAccessory.PartsInfo>(len + 16);
                for (int i = 0; i < len; i++) merged.Add(new ChaFileAccessory.PartsInfo());

                HashSet<int> keptSet = plan.GetBeforeKept(k);
                HashSet<int> takenSet = plan.GetSrcTaken(k);
                Dictionary<int, int> remap = plan.GetSrcRemap(k);
                bool locksApply = hasManualLocks && k == activeCoordIdx;

                if (bFromClone && !takeHairAcc) plan.BeforeHairCloneSource[k] = beforeHairTpl;
                if (sFromClone && takeHairAcc) plan.SrcHairCloneSource[k] = srcHairTpl;

                // 先放保留的 before 饰品（原地不动；若是扩容出的新套装 k>=bCount，仅克隆保留的发饰）
                for (int i = 0; i < bLen && i < merged.Count; i++)
                {
                    ChaFileAccessory.PartsInfo p = bParts[i];
                    if (IsEmptyAccessory(p)) continue;
                    bool isHair = IsHairOrHead(p);
                    if (bFromClone && !isHair) continue;
                    bool keepThis = (locksApply && manualLocks.Contains(i))
                        || (isHair && !takeHairAcc)
                        || (!isHair && !takeClothesAcc);
                    if (keepThis)
                    {
                        merged[i] = p;
                        keptSet.Add(i);
                    }
                }

                // 再放需要从 src 取入的饰品（优先原位，撞槽顺位找空槽；若空槽不足则自动扩容，绝不丢槽）
                List<int> deferredSrc = new List<int>();
                for (int i = 0; i < sLen; i++)
                {
                    ChaFileAccessory.PartsInfo p = sParts[i];
                    if (IsEmptyAccessory(p)) continue;
                    bool isHair = IsHairOrHead(p);
                    if (sFromClone && !isHair) continue;
                    bool takeThis = (isHair && takeHairAcc && !locksApply)
                        || (!isHair && takeClothesAcc);
                    if (!takeThis) continue;
                    takenSet.Add(i);
                    if (i < merged.Count && IsEmptyAccessory(merged[i]) && !keptSet.Contains(i))
                    {
                        merged[i] = p;
                    }
                    else
                    {
                        deferredSrc.Add(i);
                    }
                }

                for (int d = 0; d < deferredSrc.Count; d++)
                {
                    int oldSlot = deferredSrc[d];
                    int free = -1;
                    for (int j = oldSlot + 1; j < merged.Count; j++)
                        if (IsEmptyAccessory(merged[j]) && !keptSet.Contains(j)) { free = j; break; }
                    if (free < 0)
                        for (int j = 0; j < oldSlot && j < merged.Count; j++)
                            if (IsEmptyAccessory(merged[j]) && !keptSet.Contains(j)) { free = j; break; }
                    if (free < 0)
                    {
                        merged.Add(new ChaFileAccessory.PartsInfo());
                        free = merged.Count - 1;
                    }
                    merged[free] = sParts[oldSlot];
                    if (free != oldSlot) remap[oldSlot] = free;
                }

                // 裁掉尾部全空槽（最少保留 20 槽）
                int lastNonEmpty = merged.Count - 1;
                while (lastNonEmpty >= 20 && IsEmptyAccessory(merged[lastNonEmpty])) lastNonEmpty--;
                if (lastNonEmpty + 1 < merged.Count)
                    merged.RemoveRange(lastNonEmpty + 1, merged.Count - (lastNonEmpty + 1));

                if (baseCoord.accessory == null) baseCoord.accessory = new ChaFileAccessory();
                baseCoord.accessory.parts = merged.ToArray();
                outCoords[k] = baseCoord;
            }

            before.coordinate = outCoords;

            // 5) 根据权威合并后的 outCoords[k].accessory.parts[20..] 同步生成 moreAccessories v2（ShowAccessories + additionalAccessories XML），
            //    彻底避免 parts 与 XML 双份独立合并脱节、撞槽扩容丢槽及 version==2 读卡重复叠加。
            MoreAccessoriesCompat.SyncCharacterMoreAccessoriesFromCoords(before, src);

            return plan;
        }
    }

    internal static class MoreAccessoriesCompat
    {
        private static bool _resolved;
        private static object _instance;
        private static MethodInfo _arraySync;
        private static MethodInfo _manuallyUpdateUi;
        private static bool _uiGuardDone;
        private static int _uiGuardTries;

        internal static void TryPatchUI()
        {
            if (_uiGuardDone || Plugin.HarmonyInst == null) return;
            _uiGuardTries++;
            if (_uiGuardTries > 120) { _uiGuardDone = true; return; }
            try
            {
                Assembly asm = ReflectionUtil.FindAssemblyContaining("MoreAccessories");
                if (asm == null) return;
                Type type = asm.GetType("MoreAccessoriesKOI.StudioClass", false);
                if (type == null) { _uiGuardDone = true; return; }
                MethodInfo update = type.GetMethod("UpdateStudioUI", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (update == null) { _uiGuardDone = true; return; }
                Plugin.HarmonyInst.Patch(update,
                    new HarmonyMethod(typeof(Loader).GetMethod("SkipMoreAccessoriesUiWhileLoading", BindingFlags.Static | BindingFlags.NonPublic)),
                    null, null, null, null);
                _uiGuardDone = true;
                Plugin.Log.LogInfo("MoreAccessories UI guard installed on StudioClass.UpdateStudioUI.");
            }
            catch (Exception e)
            {
                _uiGuardDone = true;
                Plugin.Log.LogWarning("MoreAccessories UI guard: " + e.Message);
            }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                Assembly asm = ReflectionUtil.FindAssemblyContaining("MoreAccessories");
                if (asm == null) return;
                Type type = asm.GetType("MoreAccessoriesKOI.MoreAccessories", false);
                if (type == null) return;
                FieldInfo self = type.GetField("_self", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (self != null) _instance = self.GetValue(null);
                foreach (MethodInfo candidate in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                {
                    if (candidate.Name == "ArraySync")
                    {
                        ParameterInfo[] ps = candidate.GetParameters();
                        if (ps.Length == 1 && ps[0].ParameterType == typeof(ChaControl)) _arraySync = candidate;
                        else if (_arraySync == null && ps.Length == 1 && ps[0].ParameterType == typeof(ChaFile)) { }
                    }
                    else if (candidate.Name == "ManuallyUpdateUI" && candidate.GetParameters().Length == 0)
                    {
                        _manuallyUpdateUi = candidate;
                    }
                }
                Plugin.Log.LogInfo("MoreAccessories compat: instance=" + (_instance != null)
                    + " arraySync=" + (_arraySync != null) + " manualUi=" + (_manuallyUpdateUi != null));
            }
            catch (Exception e) { Plugin.Log.LogWarning("MoreAccessories compat resolve: " + e.Message); }
        }

        internal static void PreExpandForCoordinateCard(ChaControl ctrl, string path)
        {
            try
            {
                if (ctrl == null || string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;
                int cardExtra = ReadCardExtraCount(path);
                if (cardExtra <= 0) return;
                int need = 20 + cardExtra;
                ChaFileAccessory.PartsInfo[] parts = (ctrl.nowCoordinate != null && ctrl.nowCoordinate.accessory != null)
                    ? ctrl.nowCoordinate.accessory.parts : null;
                if (parts != null && parts.Length > need) need = parts.Length;
                EnsureShowAccessoryCapacity(ctrl, need);
            }
            catch (Exception e) { Plugin.Log.LogDebug("MoreAccessories pre-expand: " + e.Message); }
        }

        internal static void EnsureShowAccessoryCapacity(ChaControl ctrl, int minSlots)
        {
            try
            {
                if (ctrl == null || minSlots <= 0) return;
                ChaFileStatus status = ctrl.fileStatus;
                if (status == null) return;
                bool[] current = status.showAccessory;
                int length = current != null ? current.Length : 0;
                if (length >= minSlots) return;
                bool[] next = new bool[minSlots];
                for (int i = 0; i < next.Length; i++) next[i] = true;
                if (current != null) Array.Copy(current, next, length);
                status.showAccessory = next;
                Plugin.Log.LogInfo("MoreAccessories compat: showAccessory " + length + " -> " + minSlots);
            }
            catch (Exception e) { Plugin.Log.LogWarning("MoreAccessories compat grow: " + e.Message); }
        }

        /// <summary>P0 #9 修复：使用 DocumentElement（跳过 XML 声明节点 <?xml ...?>）。</summary>
        internal static int ReadCardExtraCount(string path)
        {
            bool previous = true;
            try
            {
                previous = ExtendedSave.LoadEventsEnabled;
                ExtendedSave.LoadEventsEnabled = false;
                Plugin.SkipMakerHooks = true;
                ChaFileCoordinate coordinate = new ChaFileCoordinate();
                coordinate.LoadFile(path);
                PluginData data = ExtendedSave.GetExtendedDataById(coordinate, "moreAccessories");
                if (data == null || data.data == null) return 0;
                object value;
                if (!data.data.TryGetValue("additionalAccessories", out value)) return 0;
                string xml = value as string;
                if (string.IsNullOrEmpty(xml)) return 0;
                XmlDocument document = new XmlDocument();
                document.LoadXml(xml);
                return document.DocumentElement != null ? document.DocumentElement.ChildNodes.Count : 0;
            }
            catch (Exception e) { Plugin.Log.LogWarning("MoreAccessories compat read extra: " + e.Message); return 0; }
            finally
            {
                ExtendedSave.LoadEventsEnabled = previous;
                Plugin.SkipMakerHooks = false;
            }
        }

        /// <summary>
        /// v0.11.5：根据已完成自动扩容合并的 before.coordinate[k].accessory.parts（唯一权威数据源）
        /// 重建 MoreAccessories 2.0 ExtendedData（version=2, ShowAccessories + 兼容 XML additionalAccessories），
        /// 保证 MoreAccessories 2.0 读取时 showAccessory 精确覆盖全部 20+ 槽且零重复追加。
        /// </summary>
        internal static void SyncCharacterMoreAccessoriesFromCoords(ChaFileControl before, ChaFileControl src)
        {
            try
            {
                if (before == null || before.coordinate == null) return;
                int maxLen = 20;
                for (int k = 0; k < before.coordinate.Length; k++)
                {
                    ChaFileCoordinate c = before.coordinate[k];
                    if (c == null || c.accessory == null || c.accessory.parts == null) continue;
                    if (c.accessory.parts.Length > maxLen) maxLen = c.accessory.parts.Length;
                }

                int extraCount = maxLen - 20;
                if (extraCount <= 0)
                {
                    ExtendedSave.SetExtendedDataById(before, "moreAccessories", null);
                    return;
                }

                // 规范化 before.status.showAccessory 为 20 个，多余部分写入 ShowAccessories（供 OnActualCharaLoad Concat）
                bool[] oldShow = before.status != null ? before.status.showAccessory : null;
                bool[] baseShow = new bool[20];
                for (int i = 0; i < 20; i++)
                    baseShow[i] = (oldShow == null || i >= oldShow.Length) ? true : oldShow[i];
                if (before.status != null) before.status.showAccessory = baseShow;

                bool[] extraShow = new bool[extraCount];
                for (int i = 0; i < extraCount; i++) extraShow[i] = true;

                // 生成兼容 XML（供外部工具/旧版查看；version=2 下 MoreAccessories 2.0 不会重复 Concat）
                PluginData beforeData = ExtendedSave.GetExtendedDataById(before, "moreAccessories");
                PluginData srcData = src != null ? ExtendedSave.GetExtendedDataById(src, "moreAccessories") : null;
                XmlDocument beforeDoc = ParseMoreAccXml(beforeData);
                XmlDocument srcDoc = ParseMoreAccXml(srcData);

                XmlDocument outDoc = new XmlDocument();
                XmlElement root = outDoc.CreateElement("additionalAccessories");
                root.SetAttribute("version", DetectMoreAccVersion(srcDoc, beforeDoc));
                outDoc.AppendChild(root);

                System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
                for (int k = 0; k < before.coordinate.Length; k++)
                {
                    ChaFileCoordinate c = before.coordinate[k];
                    ChaFileAccessory.PartsInfo[] parts = (c != null && c.accessory != null) ? c.accessory.parts : null;
                    if (parts == null || parts.Length <= 20) continue;

                    XmlElement setEl = outDoc.CreateElement("accessorySet");
                    setEl.SetAttribute("type", k.ToString());
                    for (int i = 20; i < parts.Length; i++)
                    {
                        ChaFileAccessory.PartsInfo p = parts[i];
                        XmlElement accEl = outDoc.CreateElement("accessory");
                        if (AccessoryMerger.IsEmptyAccessory(p))
                        {
                            accEl.SetAttribute("type", "120");
                        }
                        else
                        {
                            accEl.SetAttribute("type", p.type.ToString());
                            accEl.SetAttribute("id", p.id.ToString());
                            accEl.SetAttribute("parentKey", p.parentKey ?? string.Empty);
                            if (p.addMove != null)
                            {
                                for (int a = 0; a < 2 && a < p.addMove.GetLength(0); a++)
                                {
                                    for (int b = 0; b < 3 && b < p.addMove.GetLength(1); b++)
                                    {
                                        accEl.SetAttribute("addMove" + a + b + "x", p.addMove[a, b].x.ToString(inv));
                                        accEl.SetAttribute("addMove" + a + b + "y", p.addMove[a, b].y.ToString(inv));
                                        accEl.SetAttribute("addMove" + a + b + "z", p.addMove[a, b].z.ToString(inv));
                                    }
                                }
                            }
                            if (p.color != null)
                            {
                                for (int ci = 0; ci < 4 && ci < p.color.Length; ci++)
                                {
                                    accEl.SetAttribute("color" + ci + "r", p.color[ci].r.ToString(inv));
                                    accEl.SetAttribute("color" + ci + "g", p.color[ci].g.ToString(inv));
                                    accEl.SetAttribute("color" + ci + "b", p.color[ci].b.ToString(inv));
                                    accEl.SetAttribute("color" + ci + "a", p.color[ci].a.ToString(inv));
                                }
                            }
                            accEl.SetAttribute("hideCategory", p.hideCategory.ToString());
                            accEl.SetAttribute("noShake", p.noShake ? "true" : "false");
                        }
                        setEl.AppendChild(accEl);
                    }
                    root.AppendChild(setEl);
                }

                PluginData outPd = new PluginData();
                outPd.version = 2;
                outPd.data = new Dictionary<string, object>();
                outPd.data["ShowAccessories"] = EncodeMsgPackBoolArray(extraShow);
                if (root.ChildNodes.Count > 0)
                    outPd.data["additionalAccessories"] = outDoc.OuterXml;
                ExtendedSave.SetExtendedDataById(before, "moreAccessories", outPd);
                Plugin.Log.LogInfo("MoreAccessories synced (chara): maxSlots=" + maxLen + " extra=" + extraCount);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("MoreAccessories sync from coords failed: " + e.Message);
            }
        }

        private static byte[] EncodeMsgPackBoolArray(bool[] values)
        {
            int n = values != null ? values.Length : 0;
            List<byte> buf = new List<byte>(n + 5);
            if (n <= 15)
            {
                buf.Add((byte)(0x90 | n));
            }
            else if (n <= 65535)
            {
                buf.Add(0xDC);
                buf.Add((byte)((n >> 8) & 0xFF));
                buf.Add((byte)(n & 0xFF));
            }
            else
            {
                buf.Add(0xDD);
                buf.Add((byte)((n >> 24) & 0xFF));
                buf.Add((byte)((n >> 16) & 0xFF));
                buf.Add((byte)((n >> 8) & 0xFF));
                buf.Add((byte)(n & 0xFF));
            }
            for (int i = 0; i < n; i++)
                buf.Add(values[i] ? (byte)0xC3 : (byte)0xC2);
            return buf.ToArray();
        }

        private static XmlDocument ParseMoreAccXml(PluginData pd)
        {
            if (pd == null || pd.data == null) return null;
            object val;
            if (!pd.data.TryGetValue("additionalAccessories", out val)) return null;
            string xml = val as string;
            if (string.IsNullOrEmpty(xml)) return null;
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            return doc;
        }

        private static string DetectMoreAccVersion(XmlDocument srcDoc, XmlDocument beforeDoc)
        {
            XmlDocument[] docs = { srcDoc, beforeDoc };
            for (int i = 0; i < docs.Length; i++)
            {
                XmlDocument doc = docs[i];
                if (doc == null || doc.DocumentElement == null || doc.DocumentElement.Attributes == null) continue;
                XmlAttribute v = doc.DocumentElement.Attributes["version"];
                if (v != null && !string.IsNullOrEmpty(v.Value)) return v.Value;
            }
            return "2.0.21.1";
        }

        internal static void SyncArrays(ChaControl ctrl)
        {
            try
            {
                Resolve();
                if (_arraySync == null || ctrl == null) return;
                if (_arraySync.IsStatic) _arraySync.Invoke(null, new object[] { ctrl });
                else if (_instance != null) _arraySync.Invoke(_instance, new object[] { ctrl });
            }
            catch (Exception e) { Plugin.Log.LogWarning("MoreAccessories compat sync: " + e.Message); }
        }

        internal static void RefreshNativeUI()
        {
            try
            {
                Resolve();
                if (_manuallyUpdateUi == null) return;
                if (_manuallyUpdateUi.IsStatic) _manuallyUpdateUi.Invoke(null, null);
                else if (_instance != null) _manuallyUpdateUi.Invoke(_instance, null);
            }
            catch (Exception e) { Plugin.Log.LogDebug("MoreAccessories compat refresh UI: " + e.Message); }
        }
    }
}
