using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using ExtensibleSaveFormat;
using HarmonyLib;
using Studio;
using UnityEngine;

namespace StudioPartialLoad
{
    internal static class Patches
    {
        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglCoordeLoadClothes")]
        internal static class ForceCoordToggleClothes
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglCoordeLoadAcs")]
        internal static class ForceCoordToggleAcs
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglChaLoadFace")]
        internal static class ForceCharaToggleFace
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglChaLoadBody")]
        internal static class ForceCharaToggleBody
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglChaLoadHair")]
        internal static class ForceCharaToggleHair
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglChaLoadParam")]
        internal static class ForceCharaToggleParam
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(ChaCustom.CustomFileWindow), "get_tglChaLoadCoorde")]
        internal static class ForceCharaToggleCoorde
        {
            [HarmonyPostfix]
            private static void Postfix(UnityEngine.UI.Toggle __result)
            {
                if (__result == null || __result.isOn) return;
                if (!Plugin.Enabled.Value) return;
                if (!ReflectionUtil.InMakerNow()) return;
                __result.isOn = true;
            }
        }

        [HarmonyPatch(typeof(OCIChar), "LoadClothesFile")]
        internal static class LoadClothesFilePatch
        {
            [HarmonyPrefix]
            private static bool Prefix(OCIChar __instance, string _path, out bool __state)
            {
                if (Plugin.Bypass)
                {
                    __state = true;
                    return true;
                }
                if (!Plugin.Enabled.Value)
                {
                    // 即使部分读取已关闭，也在读卡前预扩容 showAccessory，防止 20+ 槽服装卡首次加载时 MoreAccessories 越界崩溃
                    MoreAccessoriesCompat.PreExpandForCoordinateCard(__instance != null ? __instance.charInfo : null, _path);
                    __state = true;
                    return true;
                }
                bool runOrig = Loader.HandleCoordinate(__instance, _path);
                __state = runOrig;
                return runOrig;
            }

            [HarmonyPostfix]
            private static void Postfix(OCIChar __instance, bool __state)
            {
                if (!__state || !Plugin.Enabled.Value || Loader.LoadInProgress) return;
                SkirtPhysicsFixer.OnAfterReload(__instance);
            }
        }

        [HarmonyPatch(typeof(OCIChar), "ChangeChara")]
        internal static class ChangeCharaPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(OCIChar __instance, string _path, out bool __state)
            {
                if (Plugin.Bypass || !Plugin.Enabled.Value)
                {
                    __state = true;
                    return true;
                }
                bool runOrig = Loader.HandleCharacter(__instance, _path);
                __state = runOrig;
                return runOrig;
            }

            [HarmonyPostfix]
            private static void Postfix(OCIChar __instance, bool __state)
            {
                if (!__state || !Plugin.Enabled.Value || Loader.LoadInProgress) return;
                SkirtPhysicsFixer.OnAfterReload(__instance);
            }
        }
    }

    internal static class Loader
    {
        /// <summary>服装卡饰品模式：false=覆盖（保留未勾选类别及细分未选槽位），true=追加到空槽（保留全部现有饰品）。</summary>
        internal static bool AppendMode;
        internal static bool KeepAllSlotsFlag;
        internal static string StatusMessage = "";

        internal static readonly Dictionary<int, HashSet<int>> HairLocks = new Dictionary<int, HashSet<int>>();
        internal static readonly HashSet<int> KeepSlots = new HashSet<int>();

        // 1 级撤销快照：读卡操作使用临时完整角色卡；手动移除饰品使用轻量内存级单槽快照（零写盘零重载）
        internal sealed class AccessoryUndoSnapshot
        {
            public ChaControl Ctrl;
            public int CoordIdx;
            public string Label;
            public Dictionary<int, ChaFileAccessory.PartsInfo> SavedParts;
            public Dictionary<int, bool> SavedShowFlags;
            public HashSet<int> SavedKeepSlots;
            public List<KeyValuePair<FieldInfo, object>> SavedMeEntries;
            public Dictionary<int, object> SavedHacEntries;
        }

        private static string _undoPath;
        private static OCIChar _undoTarget;
        private static string _undoLabel;
        private static AccessoryUndoSnapshot _accUndo;

        internal static bool HasUndo
        {
            get
            {
                if (_accUndo != null && _accUndo.Ctrl != null && _accUndo.SavedParts != null && _accUndo.SavedParts.Count > 0)
                    return true;
                return !string.IsNullOrEmpty(_undoPath) && _undoTarget != null && File.Exists(_undoPath);
            }
        }
        internal static bool LoadInProgress;

        private static bool _suppressNonUarCardWrite;

        internal static void PatchExtendedSave(Harmony harmony)
        {
            try
            {
                MethodInfo cardWrite = typeof(ExtendedSave).GetMethod("CardWriteEvent",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (cardWrite != null)
                {
                    harmony.Patch(cardWrite,
                        new HarmonyMethod(typeof(Loader).GetMethod("CardWriteEventPrefix", BindingFlags.Static | BindingFlags.NonPublic)),
                        null, null, null, null);
                    Plugin.Log.LogInfo("extsave patch ok: ExtendedSave.CardWriteEvent");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("extsave patch CardWriteEvent failed: " + e.Message); }
        }

        /// <summary>
        /// 在写出内部合并临时卡 filteredPath 时，仅放行 UniversalAutoResolver 写入 Sideloader 槽位映射，
        /// 屏蔽 KKAPI / Pushup / ABMX / MaterialEditor / JetPack 对游离 ChaFileControl 触发全场景保存回调！
        /// </summary>
        private static bool CardWriteEventPrefix(ChaFile file)
        {
            if (!_suppressNonUarCardWrite) return true;
            try
            {
                FieldInfo evField = typeof(ExtendedSave).GetField("CardBeingSaved",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                Delegate del = evField != null ? evField.GetValue(null) as Delegate : null;
                if (del != null)
                {
                    Delegate[] list = del.GetInvocationList();
                    for (int i = 0; i < list.Length; i++)
                    {
                        Delegate d = list[i];
                        if (d == null || d.Method == null || d.Method.DeclaringType == null) continue;
                        string typeName = d.Method.DeclaringType.FullName ?? "";
                        if (typeName.IndexOf("UniversalAutoResolver", StringComparison.OrdinalIgnoreCase) >= 0
                            || typeName.IndexOf("Sideloader.AutoResolver", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            try { d.DynamicInvoke(new object[] { file }); }
                            catch (Exception ex) { Plugin.Log.LogWarning("UAR card save during filtered write: " + ex.Message); }
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CardWriteEventPrefix: " + e.Message); }
            return false;
        }

        internal static bool[] GetLoadKindsArray()
        {
            return new bool[]
            {
                Plugin.Kind0, Plugin.Kind1, Plugin.Kind2, Plugin.Kind3, Plugin.Kind4,
                Plugin.Kind5, Plugin.Kind6, Plugin.Kind7, Plugin.Kind8
            };
        }

        internal static bool[] GetKeptKindsArray(bool keepAllClothes, bool[] loadKinds)
        {
            bool[] kept = new bool[9];
            for (int i = 0; i < 9; i++)
                kept[i] = keepAllClothes || (loadKinds != null && i < loadKinds.Length && !loadKinds[i]);
            return kept;
        }

        internal static void Tick()
        {
            try
            {
                if (!PartialLoadWindow.IsTypingPresetName() && Plugin.ToggleKey.Value.IsDown()) PartialLoadWindow.ToggleOpen();
                MoreAccessoriesCompat.TryPatchUI();
                if (Plugin.Enabled.Value)
                {
                    MaterialEditBridge.EnsurePatched();
                }
            }
            catch { }
        }

        internal static bool SkipMoreAccessoriesUiWhileLoading()
        {
            return !Plugin.Bypass && !LoadInProgress;
        }

        // ------------------------------------------------------------ 撤销快照管理与安全保存

        /// <summary>
        /// 关键修复（MoreOutfits + BreastPhysicsController 兼容性）：
        /// 当角色当前处于额外服装（coordinateType >= 7）时，直接调用 SaveCharaFile 会触发 PushupController.OnCardBeingSaved
        /// -> ChangeBustSoftness -> BreastPhysicsController.isEnabledNowBust() 查 dict[(CoordinateType)idx] 报 KeyNotFoundException！
        /// 保存瞬间先 AssignCoordinate(origIdx)，再临时将 coordinateType 归 0 完成安全保存，finally 立即恢复原 idx 并清掉 Pushup 协程。
        /// </summary>
        private static bool SafeSaveLiveCharaFile(ChaControl ctrl, string outPath, out int origCoordIdx)
        {
            ContourHighlighter.Clear();
            origCoordIdx = 0;
            if (ctrl == null || ctrl.chaFile == null || ctrl.fileStatus == null) return false;
            origCoordIdx = ctrl.fileStatus.coordinateType;
            try { ctrl.AssignCoordinate((ChaFileDefine.CoordinateType)origCoordIdx); } catch { }

            bool clamped = origCoordIdx < 0 || origCoordIdx >= GameCompat.DefaultCoordCount;
            if (clamped) ctrl.fileStatus.coordinateType = 0;
            try
            {
                using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
                {
                    return ctrl.chaFile.SaveCharaFile(fs, false);
                }
            }
            finally
            {
                if (clamped) ctrl.fileStatus.coordinateType = origCoordIdx;
                AbmxAndBustMerger.CancelPendingPushupCoroutines(ctrl);
            }
        }

        private static void SaveUndoSnapshot(OCIChar ch, string label)
        {
            if (ch == null || ch.charInfo == null || ch.charInfo.chaFile == null) return;
            try
            {
                string snap = NewTempPath();
                int origIdx;
                if (!SafeSaveLiveCharaFile(ch.charInfo, snap, out origIdx))
                {
                    TryDelete(snap);
                    return;
                }
                ClearUndoSnapshot();
                _undoPath = snap;
                _undoTarget = ch;
                _undoLabel = label;
            }
            catch { }
        }

        private static void SetUndoFromExistingFile(OCIChar ch, string existingPath, string label)
        {
            if (ch == null || string.IsNullOrEmpty(existingPath) || !File.Exists(existingPath)) return;
            try
            {
                string snap = NewTempPath();
                File.Copy(existingPath, snap, true);
                ClearUndoSnapshot();
                _undoPath = snap;
                _undoTarget = ch;
                _undoLabel = label;
            }
            catch { }
        }

        internal static void SaveAccessoryUndoSnapshot(AccessoryUndoSnapshot snap)
        {
            if (snap == null || snap.Ctrl == null || snap.SavedParts == null || snap.SavedParts.Count == 0) return;
            ClearUndoSnapshot();
            _accUndo = snap;
        }

        internal static void ClearUndoSnapshot()
        {
            TryDelete(_undoPath);
            _undoPath = null;
            _undoTarget = null;
            _undoLabel = null;
            _accUndo = null;
        }

        internal static void PerformUndo()
        {
            if (_accUndo != null)
            {
                PerformAccessoryUndo();
                return;
            }
            if (!HasUndo) { StatusMessage = "暂无可撤销的记录。"; return; }
            string path = _undoPath;
            OCIChar ch = _undoTarget;
            string lbl = _undoLabel;
            _undoPath = null;
            _undoTarget = null;
            _undoLabel = null;
            try
            {
                Plugin.Bypass = true;
                LoadInProgress = true;
                DynamicBoneDataMerger.ClearAllLiveDbdeBeforeCharaReload(ch != null ? ch.charInfo : null);
                ch.ChangeChara(path);
                SkirtPhysicsFixer.OnAfterReload(ch);
                StatusMessage = "已撤销上次读取 (" + lbl + ")。";
                Plugin.Log.LogInfo("Undo restored: " + lbl);
            }
            catch (Exception e)
            {
                StatusMessage = "撤销失败: " + e.Message;
                Plugin.Log.LogError("Undo failed: " + e);
            }
            finally
            {
                Plugin.Bypass = false;
                LoadInProgress = false;
                TryDelete(path);
                PartialLoadWindow.InvalidateSlotCache();
            }
        }

        private static void PerformAccessoryUndo()
        {
            AccessoryUndoSnapshot snap = _accUndo;
            _accUndo = null;
            if (snap == null || snap.Ctrl == null || snap.Ctrl.nowCoordinate == null || snap.Ctrl.nowCoordinate.accessory == null)
            {
                StatusMessage = "原角色已失效，无法撤销饰品移除。";
                return;
            }
            ChaControl ctrl = snap.Ctrl;
            try
            {
                ContourHighlighter.Clear();
                int curCoord = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;
                if (curCoord != snap.CoordIdx)
                {
                    StatusMessage = "当前已切换至其他套装，请切回原套装后再操作。";
                    _accUndo = snap;
                    return;
                }

                // 确保槽位容量足以容纳待还原的 20+ 扩展槽
                int maxSlot = -1;
                foreach (int slot in snap.SavedParts.Keys) if (slot > maxSlot) maxSlot = slot;
                ChaFileAccessory.PartsInfo[] curParts = ctrl.nowCoordinate.accessory.parts;
                if (curParts != null && maxSlot >= curParts.Length)
                {
                    int newLen = maxSlot + 1;
                    ChaFileAccessory.PartsInfo[] grown = new ChaFileAccessory.PartsInfo[newLen];
                    Array.Copy(curParts, grown, curParts.Length);
                    for (int i = curParts.Length; i < newLen; i++) grown[i] = new ChaFileAccessory.PartsInfo();
                    ctrl.nowCoordinate.accessory.parts = grown;
                    MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, newLen);
                    MoreAccessoriesCompat.SyncArrays(ctrl);
                }

                List<int> sortedSlots = new List<int>(snap.SavedParts.Keys);
                sortedSlots.Sort();

                ChaFileAccessory.PartsInfo[] fileCoordParts = null;
                if (ctrl.chaFile != null && ctrl.chaFile.coordinate != null
                    && curCoord >= 0 && curCoord < ctrl.chaFile.coordinate.Length
                    && ctrl.chaFile.coordinate[curCoord] != null
                    && ctrl.chaFile.coordinate[curCoord].accessory != null)
                {
                    fileCoordParts = ctrl.chaFile.coordinate[curCoord].accessory.parts;
                }

                for (int i = 0; i < sortedSlots.Count; i++)
                {
                    int slot = sortedSlots[i];
                    ChaFileAccessory.PartsInfo saved = snap.SavedParts[slot];
                    if (saved == null) continue;

                    curParts = ctrl.nowCoordinate.accessory.parts;
                    if (curParts == null || slot < 0 || slot >= curParts.Length) continue;

                    AccessoryMerger.CopyPartsInfoInto(saved, curParts[slot]);
                    ctrl.ChangeAccessory(slot, saved.type, saved.id, saved.parentKey ?? string.Empty, true);

                    // 重新取最新引用，写回精准颜色/位置/开关（避免 Maker 默认配色覆写）
                    curParts = ctrl.nowCoordinate.accessory.parts;
                    if (curParts != null && slot < curParts.Length)
                    {
                        AccessoryMerger.CopyPartsInfoInto(saved, curParts[slot]);
                        try { ctrl.ChangeAccessoryColor(slot); } catch { }
                        try { ctrl.UpdateAccessoryMoveFromInfo(slot); } catch { }
                    }
                    if (fileCoordParts != null && slot < fileCoordParts.Length && fileCoordParts[slot] != null)
                    {
                        AccessoryMerger.CopyPartsInfoInto(saved, fileCoordParts[slot]);
                    }

                    bool show = true;
                    if (snap.SavedShowFlags != null && snap.SavedShowFlags.TryGetValue(slot, out show))
                    {
                        if (ctrl.fileStatus != null && ctrl.fileStatus.showAccessory != null && slot < ctrl.fileStatus.showAccessory.Length)
                            ctrl.fileStatus.showAccessory[slot] = show;
                        try { ctrl.SetAccessoryState(slot, show); } catch { }
                    }

                    if (snap.SavedKeepSlots != null && snap.SavedKeepSlots.Contains(slot))
                        KeepSlots.Add(slot);
                }

                ExtDataMerger.RestoreRemovedAccessoryExtData(ctrl, curCoord, snap.SavedMeEntries, snap.SavedHacEntries);
                MoreAccessoriesCompat.RefreshNativeUI();
                if (ReflectionUtil.InMakerNow())
                {
                    ChaCustom.CustomBase cb = Singleton<ChaCustom.CustomBase>.Instance;
                    if (cb != null) cb.updateCustomUI = true;
                }
                PartialLoadWindow.InvalidateSlotCache();

                StatusMessage = "已撤销饰品移除 (" + snap.Label + ")。";
                Plugin.Log.LogInfo("Lightweight accessory undo restored: " + snap.Label);
            }
            catch (Exception e)
            {
                StatusMessage = "饰品撤销失败: " + e.Message;
                Plugin.Log.LogError("Lightweight accessory undo failed: " + e);
            }
        }

        // ------------------------------------------------------------ 锁定工具

        private static int Key(ChaControl ctrl) { return ctrl != null ? ctrl.GetInstanceID() : 0; }

        internal static HashSet<int> GetLock(ChaControl ctrl)
        {
            if (ctrl == null) return new HashSet<int>();
            HashSet<int> set;
            if (!HairLocks.TryGetValue(Key(ctrl), out set))
            {
                set = new HashSet<int>();
                HairLocks[Key(ctrl)] = set;
            }
            return set;
        }

        internal static int LockHairAccessories(ChaControl ctrl)
        {
            if (ctrl == null) return 0;
            HashSet<int> set = GetLock(ctrl);
            set.Clear();
            ChaFileAccessory.PartsInfo[] parts = ReflectionUtil.GetCurrentParts(ctrl);
            if (parts != null)
            {
                for (int i = 0; i < parts.Length; i++)
                    if (AccessoryMerger.IsHairOrHead(parts[i])) set.Add(i);
            }
            Plugin.Log.LogInfo("Hair lock -> " + DescribeSet1Based(set));
            return set.Count;
        }

        internal static void ClearHairLock(ChaControl ctrl)
        {
            if (ctrl != null) HairLocks.Remove(Key(ctrl));
        }

        internal static int[] LockedSlots(ChaControl ctrl)
        {
            HashSet<int> set = GetLock(ctrl);
            List<int> list = new List<int>(set);
            list.Sort();
            return list.ToArray();
        }

        // ------------------------------------------------------------ Studio 服装卡读取

        internal static bool HandleCoordinate(OCIChar ch, string path)
        {
            ContourHighlighter.Clear();
            if (ch == null || ch.charInfo == null || string.IsNullOrEmpty(path) || !File.Exists(path))
                return true;

            ChaControl ctrl = ch.charInfo;
            ChaFileCoordinate current = ctrl.nowCoordinate;
            if (current == null) return true;

            if (!Plugin.AnyCoordinateSelected()) { StatusMessage = "没有勾选任何服装卡项目，未读取。"; return false; }

            bool[] loadKinds = GetLoadKindsArray();
            bool allKinds = true;
            for (int i = 0; i < loadKinds.Length; i++) if (!loadKinds[i]) allKinds = false;

            bool keepAllAcc = KeepAllSlotsFlag || (!Plugin.KClothesAcc && !Plugin.KHairAcc);

            // 先检查卡的 MoreAccessories 额外槽位容量，哪怕是 pureNative 也要先扩容防 42 槽崩溃！
            ChaFileAccessory.PartsInfo[] beforeParts = current.accessory != null ? current.accessory.parts : null;
            try
            {
                int cardExtra = MoreAccessoriesCompat.ReadCardExtraCount(path);
                int needSlots = 20 + cardExtra;
                if (AppendMode && beforeParts != null) needSlots += beforeParts.Length;
                if (beforeParts != null && beforeParts.Length > needSlots) needSlots = beforeParts.Length;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, needSlots);
            }
            catch (Exception e) { Plugin.Log.LogWarning("MoreAccessories compat pre: " + e.Message); }

            bool pureNative = Plugin.AllCoordinateMainSelected() && !KeepAllSlotsFlag
                && !AppendMode && allKinds && KeepSlots.Count == 0;
            if (pureNative)
            {
                SaveUndoSnapshot(ch, "服装卡:" + Path.GetFileName(path));
                DynamicBoneDataMerger.PruneLiveDbdeForFullCoordinateLoad(ctrl);
                StatusMessage = "已完整读取服装卡: " + Path.GetFileName(path);
                return true;
            }

            SaveUndoSnapshot(ch, "服装卡:" + Path.GetFileName(path));

            // P0 #8 修复：LoadInProgress = true 严格置于 try/finally 保护内
            LoadInProgress = true;
            try
            {
                ChaFileClothes beforeClothes = current.clothes;
                PluginData beforeKcox = ExtendedSave.GetExtendedDataById(current, "KCOX");
                AbmxAndBustMerger.CoordBoneSnapshot beforeBones = AbmxAndBustMerger.CaptureLiveCoordinateBones(ctrl);
                PluginData beforePushup = ExtendedSave.GetExtendedDataById(current, AbmxAndBustMerger.PushupId);
                PluginData beforeHac = ExtendedSave.GetExtendedDataById(current, ExtDataMerger.HairAccId);
                byte beforeShoes = ctrl.fileStatus.shoesType;

                bool[] keptClothes = GetKeptKindsArray(!Plugin.KClothes, loadKinds);
                bool effClothesAcc = !keepAllAcc && Plugin.KClothesAcc;
                bool effHairAcc = !keepAllAcc && Plugin.KHairAcc;
                HashSet<int> preKeptAcc = keepAllAcc ? null : AccessoryMerger.ComputeCoordinateKeptSlots(
                    beforeParts, Plugin.KClothesAcc, Plugin.KHairAcc, KeepSlots, KeepAllSlotsFlag, AppendMode);
                DynamicBoneDataMerger.LiveCoordDbdeSnapshot beforeDbde = DynamicBoneDataMerger.SnapshotAndPruneLiveCoordinateDbde(
                    ctrl, current, Plugin.KClothes, Plugin.KClothesBone, loadKinds, effClothesAcc, effHairAcc, preKeptAcc);
                MaterialEditBridge.Set(ctrl, preKeptAcc, null, keepAllAcc, !Plugin.KClothes, keptClothes);

                Plugin.Bypass = true;
                try { ch.LoadClothesFile(path); }
                catch (Exception e)
                {
                    StatusMessage = "服装卡读取失败: " + e.Message;
                    Plugin.Log.LogError("native coordinate load failed: " + e);
                    MaterialEditBridge.ClearImmediate(ctrl);
                    return false;
                }
                finally { Plugin.Bypass = false; }

                // 1) 合并服装（P0 #1 & #10 修复）
                if (!Plugin.KClothes && beforeClothes != null)
                {
                    current.clothes = beforeClothes;
                    ctrl.fileStatus.shoesType = beforeShoes;
                }
                else
                {
                    ClothesMerger.MergeClothes(current.clothes, beforeClothes, !Plugin.KClothes, loadKinds, ctrl, beforeShoes);
                }

                // 2) 合并饰品（服装饰品 / 头发饰品 独立控制 + 真正的追加到空槽模式）并通知 MaterialEditBridge 槽号重映射
                Dictionary<int, int> remapped = null;
                if (current.accessory != null)
                {
                    current.accessory.parts = AccessoryMerger.MergeCoordinateAccessories(
                        beforeParts, current.accessory.parts, Plugin.KClothesAcc, Plugin.KHairAcc,
                        KeepSlots, KeepAllSlotsFlag, AppendMode, out remapped);
                    MaterialEditBridge.SetRemappedSlots(ctrl, remapped);
                }

                MoreAccessoriesCompat.SyncArrays(ctrl);

                // 3) 服装贴图 / 骨骼（身体骨骼 + 服装骨骼，含 ABMX、BonerStateSync、DBDE/DBE）/ 发饰自定义(HAC) / 坐标级 Pushup
                if (!Plugin.KClothesOverlays)
                    ExtendedSave.SetExtendedDataById(current, "KCOX", beforeKcox);
                AbmxAndBustMerger.FilterCoordinateExtBones(current, beforeBones, Plugin.KBodyBone, Plugin.KClothesBone);
                DynamicBoneDataMerger.FilterCoordinateDynamicBoneData(
                    ctrl, current, beforeDbde, Plugin.KClothes, Plugin.KClothesBone, loadKinds,
                    effClothesAcc, effHairAcc, preKeptAcc, remapped, true);
                if (!Plugin.KHairAcc && !AppendMode)
                    ExtendedSave.SetExtendedDataById(current, ExtDataMerger.HairAccId, beforeHac);
                AbmxAndBustMerger.MergeCoordinatePushup(current, beforePushup, !Plugin.KClothes, loadKinds);

                // 4) AssignCoordinate 前后确保 showAccessory 容量足够
                ChaFileDefine.CoordinateType type = (ChaFileDefine.CoordinateType)ctrl.fileStatus.coordinateType;
                int mergedSlots = current.accessory != null && current.accessory.parts != null ? current.accessory.parts.Length : 20;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, mergedSlots);
                ctrl.AssignCoordinate(type);
                int postSlots = ctrl.nowCoordinate != null && ctrl.nowCoordinate.accessory != null && ctrl.nowCoordinate.accessory.parts != null
                    ? ctrl.nowCoordinate.accessory.parts.Length : mergedSlots;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, postSlots);
                MoreAccessoriesCompat.SyncArrays(ctrl);

                ctrl.Reload(false, true, true, true);

                // 关键修复（胸部/骨骼）：服装卡只调用 OnCoordinateBeingLoaded，随后把原角色保留类别的实时 ABMX 骨骼精确恢复回 BoneController！
                ReloadControllersForCoordinate(ctrl);
                AbmxAndBustMerger.ApplyPreservedLiveCoordinateBones(ctrl, beforeBones, Plugin.KBodyBone, Plugin.KClothesBone);
                SkirtPhysicsFixer.OnAfterReload(ch);

                if (ReflectionUtil.InStudioNow())
                    Studio.Studio.Instance.StartCoroutine(ClothesMerger.EnsureClothesVisible(ctrl));

                StatusMessage = "已部分读取服装卡: " + Path.GetFileName(path);
                Plugin.Log.LogInfo("Coordinate filtered: clothes=" + Plugin.KClothes
                    + " kcox=" + Plugin.KClothesOverlays + " cAcc=" + Plugin.KClothesAcc
                    + " hAcc=" + Plugin.KHairAcc + " bodyBone=" + Plugin.KBodyBone
                    + " clothBone=" + Plugin.KClothesBone + " append=" + AppendMode);
            }
            catch (Exception e)
            {
                StatusMessage = "服装卡回滚失败: " + e.Message;
                Plugin.Log.LogError("coordinate rollback failed: " + e);
            }
            finally
            {
                LoadInProgress = false;
                MaterialEditBridge.ScheduleExpire(ctrl);
            }
            return false;
        }

        // ------------------------------------------------------------ 人物卡统一合成引擎（Studio & Maker 共用）

        /// <summary>
        /// v0.9.0 Studio 与 Maker 共用的单次人物卡合并引擎：
        /// 保存当前角色 beforePath（立刻清理 Pushup 残留协程）→ 按 17 项细分与 srcPath 精确合并 →
        /// 屏蔽非 UAR 的 CardWriteEvent 写出 filteredPath 并配置 MaterialEditBridge。
        /// </summary>
        private static bool BuildFilteredCharacterCard(
            ChaControl ctrl,
            string srcPath,
            out string beforePath,
            out string filteredPath)
        {
            beforePath = NewTempPath();
            filteredPath = NewTempPath();
            ChaFileControl target = ctrl != null ? ctrl.chaFile : null;
            if (target == null) return false;

            int idx;
            if (!SafeSaveLiveCharaFile(ctrl, beforePath, out idx))
            {
                StatusMessage = "当前人物数据保存失败。";
                return false;
            }

            ChaFileControl src = new ChaFileControl();
            if (!GameCompat.LoadSourceCharaCard(src, srcPath) || src.custom == null || src.coordinate == null)
            {
                StatusMessage = "人物卡读取失败。";
                return false;
            }
            ChaFileControl before = new ChaFileControl();
            if (!before.LoadCharaFile(beforePath, 255, true, true) || before.custom == null || before.coordinate == null)
            {
                StatusMessage = "回滚数据读取失败。";
                return false;
            }

            // 1) 基础段落合并（保护原性别防跨性别骨骼崩溃；身体按「身材+胸 / 身高头大 / 基础肤色」三独立通道精确合并）
            if (Plugin.CFace) before.custom.face = src.custom.face;
            MergeBodyFields(before.custom, src.custom, Plugin.CBody, Plugin.CBodyHeightHead, Plugin.CBodySkinBase);
            if (Plugin.CHair) before.custom.hair = src.custom.hair;
            if (Plugin.CInfo)
            {
                byte origSex = before.parameter != null ? before.parameter.sex : (byte)1;
                before.parameter = src.parameter;
                if (before.parameter != null) before.parameter.sex = origSex;
                GameCompat.CopyExtraCharaInfo(before, src);
            }

            // 2) 服装本体 + 服装饰品 + 头发饰品 精确三分离合并（完整支持 MoreOutfits 额外套装与 moreAccessories 20+ 槽）
            AccessoryMerger.CharacterAccMergePlan accPlan = AccessoryMerger.MergeCharacterClothesAndAccessories(
                before, src, Plugin.CClothes, Plugin.CClothesAcc, Plugin.CHairAcc, idx, null, false);

            int finalCoordCount = before.coordinate != null ? before.coordinate.Length : GameCompat.DefaultCoordCount;
            int safeCoordIdx = (idx >= 0 && idx < finalCoordCount) ? idx : 0;
            if (before.status != null) before.status.coordinateType = safeCoordIdx;
            if (ctrl.fileStatus != null && ctrl.fileStatus.coordinateType >= finalCoordCount)
                ctrl.fileStatus.coordinateType = safeCoordIdx;

            // 3) 扩展数据合并：KCOX + 脸/身/眼三通道 KSOX（覆盖全部 0..finalCoordCount-1 套装）+ Pushup/BreastPhysics + 4 类 ABMX + 第三方(Uncensor/HAC/ME)
            if (Plugin.CClothesOverlays)
                ExtendedSave.SetExtendedDataById(before, "KCOX", ExtendedSave.GetExtendedDataById(src, "KCOX"));
            ExtDataMerger.MergeCharacterKsox(before, src, Plugin.CFaceOverlay, Plugin.CBodyOverlay, Plugin.CEyeOverlay, finalCoordCount);

            AbmxAndBustMerger.MergeCharacterBustAndPushup(before, src, Plugin.CBody, Plugin.CClothes);
            AbmxAndBustMerger.MergeCharacterAbm(
                ctrl, before, src, Plugin.CFaceBone, Plugin.CBodyBone, Plugin.CClothesBone,
                Plugin.CHair || Plugin.CHairAcc);
            AbmxAndBustMerger.MergeCharacterBonerStateSync(before, src, Plugin.CBodyBone, Plugin.CClothesBone);
            DynamicBoneDataMerger.MergeCharacterDynamicBoneData(
                before, src, Plugin.CClothes, Plugin.CClothesBone, Plugin.CBody, Plugin.CBodyBone,
                Plugin.CHair, Plugin.CClothesAcc, Plugin.CHairAcc, finalCoordCount, accPlan);
            ExtDataMerger.MergeCharacterThirdPartyExtData(
                ctrl, before, src, Plugin.CFace, Plugin.CBody, Plugin.CHair, Plugin.CClothes, Plugin.CClothesAcc, Plugin.CHairAcc,
                Plugin.CFaceMat, Plugin.CEyeMat, Plugin.CBodyMat, null, false, accPlan);

            // 4) 设置 MaterialEditBridge 并写出 filteredPath（屏蔽非 UAR CardWriteEvent 防全场景污染）
            bool keepAllClothes = !Plugin.CClothes;
            bool keepAllAcc = !Plugin.CClothesAcc && !Plugin.CHairAcc;
            HashSet<int> keptActiveSlots = null;
            if (!keepAllAcc && accPlan != null) accPlan.BeforeKeptByCoord.TryGetValue(safeCoordIdx, out keptActiveSlots);
            MaterialEditBridge.Set(ctrl, null, keptActiveSlots, keepAllAcc, keepAllClothes, null);
            Dictionary<int, int> activeRemap = null;
            if (accPlan != null && accPlan.SrcRemapByCoord.TryGetValue(safeCoordIdx, out activeRemap) && activeRemap != null && activeRemap.Count > 0)
                MaterialEditBridge.SetRemappedSlots(ctrl, activeRemap);

            _suppressNonUarCardWrite = true;
            try
            {
                using (FileStream fs = new FileStream(filteredPath, FileMode.Create, FileAccess.Write))
                {
                    if (!before.SaveCharaFile(fs, false))
                    {
                        StatusMessage = "临时人物卡写入失败。";
                        return false;
                    }
                }
            }
            finally { _suppressNonUarCardWrite = false; }

            return true;
        }

        private static void MergeBodyFields(
            ChaFileCustom beforeCustom,
            ChaFileCustom srcCustom,
            bool takeBodyShape,
            bool takeHeightHead,
            bool takeSkinBase)
        {
            if (beforeCustom == null || srcCustom == null || srcCustom.body == null) return;
            if (beforeCustom.body == null)
            {
                if (takeBodyShape || takeHeightHead || takeSkinBase) beforeCustom.body = srcCustom.body;
                return;
            }
            if (takeBodyShape && takeHeightHead && takeSkinBase)
            {
                beforeCustom.body = srcCustom.body;
                return;
            }
            if (!takeBodyShape && !takeHeightHead && !takeSkinBase) return;

            ChaFileBody dst = beforeCustom.body;
            ChaFileBody s = srcCustom.body;

            // 1) 身高头大（Body Height = [0], Head Size = [1], Skeleton Type = typeBone）
            if (takeHeightHead)
            {
                if (dst.shapeValueBody != null && s.shapeValueBody != null)
                {
                    if (dst.shapeValueBody.Length > 0 && s.shapeValueBody.Length > 0)
                        dst.shapeValueBody[0] = s.shapeValueBody[0];
                    if (dst.shapeValueBody.Length > 1 && s.shapeValueBody.Length > 1)
                        dst.shapeValueBody[1] = s.shapeValueBody[1];
                }
                dst.typeBone = s.typeBone;
            }

            // 2) 基础肤色（Skin Type / Strength / Skin Color / Redder Areas / Skin Gloss / Detail Lines）
            if (takeSkinBase)
            {
                dst.skinId = s.skinId;
                dst.detailId = s.detailId;
                dst.detailPower = s.detailPower;
                dst.skinMainColor = s.skinMainColor;
                dst.skinSubColor = s.skinSubColor;
                dst.skinGlossPower = s.skinGlossPower;
                dst.drawAddLine = s.drawAddLine;
            }

            // 3) 身材+胸（shapeValueBody[2..end] + 胸部柔软/重量 + 乳晕/晒痕/纹身/体毛/指甲）
            if (takeBodyShape)
            {
                if (dst.shapeValueBody != null && s.shapeValueBody != null)
                {
                    int n = Math.Min(dst.shapeValueBody.Length, s.shapeValueBody.Length);
                    for (int i = 2; i < n; i++)
                        dst.shapeValueBody[i] = s.shapeValueBody[i];
                }
                dst.bustSoftness = s.bustSoftness;
                dst.bustWeight = s.bustWeight;
                if (s.paintId != null) dst.paintId = (int[])s.paintId.Clone();
                if (s.paintColor != null) dst.paintColor = (Color[])s.paintColor.Clone();
                if (s.paintLayoutId != null) dst.paintLayoutId = (int[])s.paintLayoutId.Clone();
                if (s.paintLayout != null) dst.paintLayout = (Vector4[])s.paintLayout.Clone();
                dst.sunburnId = s.sunburnId;
                dst.sunburnColor = s.sunburnColor;
                dst.nipId = s.nipId;
                dst.nipColor = s.nipColor;
                dst.nipGlossPower = s.nipGlossPower;
                dst.areolaSize = s.areolaSize;
                dst.underhairId = s.underhairId;
                dst.underhairColor = s.underhairColor;
                dst.nailColor = s.nailColor;
                dst.nailGlossPower = s.nailGlossPower;
            }
        }

        private static void RestoreCharaFileName(ChaFileControl target, string realPath)
        {
            try
            {
                PropertyInfo fp = typeof(ChaFile).GetProperty("charaFileName",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fp != null) fp.SetValue(target, Path.GetFileName(realPath), null);
            }
            catch { }
        }

        // ------------------------------------------------------------ Studio 人物卡读取

        internal static bool HandleCharacter(OCIChar ch, string path)
        {
            ContourHighlighter.Clear();
            if (ch == null || ch.charInfo == null || string.IsNullOrEmpty(path) || !File.Exists(path))
                return true;

            if (!Plugin.AnyCharacterSelected()) { StatusMessage = "没有勾选任何人物卡项目，未读取。"; return false; }

            // 全选 19 项始终零开销直通原生 ChangeChara（先留撤销快照并清理活体 DBDE 防 ClothesChanged 抢跑污染新裙）
            if (Plugin.AllCharacterSelected())
            {
                SaveUndoSnapshot(ch, "人物卡:" + Path.GetFileName(path));
                DynamicBoneDataMerger.ClearAllLiveDbdeBeforeCharaReload(ch.charInfo);
                StatusMessage = "已完整读取人物卡: " + Path.GetFileName(path);
                Plugin.Log.LogInfo("Character full-load passthrough (Studio): " + Path.GetFileName(path));
                return true;
            }

            ChaControl ctrl = ch.charInfo;
            ChaFileControl target = ctrl.chaFile;
            if (target == null) return true;

            LoadInProgress = true;
            string beforePath = null;
            string filteredPath = null;
            try
            {
                if (!BuildFilteredCharacterCard(ctrl, path, out beforePath, out filteredPath))
                    return false;

                SetUndoFromExistingFile(ch, beforePath, "人物卡:" + Path.GetFileName(path));

                Plugin.Bypass = true;
                try
                {
                    DynamicBoneDataMerger.ClearAllLiveDbdeBeforeCharaReload(ctrl);
                    ch.ChangeChara(filteredPath);
                }
                catch (Exception e)
                {
                    StatusMessage = "人物卡读取失败: " + e.Message;
                    Plugin.Log.LogError("filtered chara load failed: " + e);
                    return false;
                }
                finally { Plugin.Bypass = false; }

                RestoreCharaFileName(target, path);
                try { ch.treeNodeObject.textName = target.parameter.fullname; } catch { }
                SkirtPhysicsFixer.OnAfterReload(ch);

                StatusMessage = "已部分读取人物卡: " + Path.GetFileName(path);
                Plugin.Log.LogInfo("Character filtered (Studio): face=" + Plugin.CFace + " body=" + Plugin.CBody
                    + " hh=" + Plugin.CBodyHeightHead + " skin=" + Plugin.CBodySkinBase
                    + " hair=" + Plugin.CHair + " info=" + Plugin.CInfo
                    + " cloth=" + Plugin.CClothes + "/" + Plugin.CClothesAcc + "/" + Plugin.CHairAcc
                    + " ov=" + Plugin.CClothesOverlays + "/" + Plugin.CFaceOverlay + "/" + Plugin.CBodyOverlay + "/" + Plugin.CEyeOverlay
                    + " bone=" + Plugin.CFaceBone + "/" + Plugin.CBodyBone + "/" + Plugin.CClothesBone
                    + " mat=" + Plugin.CFaceMat + "/" + Plugin.CEyeMat + "/" + Plugin.CBodyMat);
                return false;
            }
            catch (Exception e)
            {
                StatusMessage = "人物卡回滚失败: " + e.Message;
                Plugin.Log.LogError("character rollback failed: " + e);
                return false;
            }
            finally
            {
                LoadInProgress = false;
                MaterialEditBridge.ScheduleExpire(ctrl);
                TryDelete(beforePath);
                TryDelete(filteredPath);
            }
        }

        // ------------------------------------------------------------ 控制器定向刷新

        /// <summary>服装卡专用刷新：仅触发 OnCoordinateBeingLoaded（绝不误调 OnReload 冲掉新坐标 Pushup / ABMX / ME）。</summary>
        private static void ReloadControllersForCoordinate(ChaControl ctrl)
        {
            if (ctrl == null || ctrl.nowCoordinate == null) return;
            try
            {
                Component[] comps = ctrl.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c == null || !IsCharaController(c.GetType())) continue;
                    MethodInfo[] ms = c.GetType().GetMethods(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    for (int mi = 0; mi < ms.Length; mi++)
                    {
                        if (ms[mi].Name != "OnCoordinateBeingLoaded") continue;
                        ParameterInfo[] cps = ms[mi].GetParameters();
                        if (cps.Length != 2 || cps[0].ParameterType != typeof(ChaFileCoordinate)) continue;
                        try { ms[mi].Invoke(c, new object[] { ctrl.nowCoordinate, false }); }
                        catch (Exception e2) { Plugin.Log.LogWarning("coord reload " + c.GetType().Name + ": " + e2.Message); }
                        break;
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("ReloadControllersForCoordinate: " + e.Message); }
        }

        private static bool IsCharaController(Type t)
        {
            Type b = t != null ? t.BaseType : null;
            while (b != null)
            {
                if (b.Name == "CharaCustomFunctionController") return true;
                b = b.BaseType;
            }
            return false;
        }

        // ------------------------------------------------------------ Maker (Koikatu.exe)

        private static bool _makerCoordActive;
        private static ChaControl _makerCtrl;
        private static ChaFileClothes _mcClothes;
        private static ChaFileAccessory.PartsInfo[] _mcParts;
        private static PluginData _mcKcox;
        private static AbmxAndBustMerger.CoordBoneSnapshot _mcBones;
        private static DynamicBoneDataMerger.LiveCoordDbdeSnapshot _mcDbde;
        private static HashSet<int> _mcKeptAcc;
        private static bool _mcEffClothesAcc;
        private static bool _mcEffHairAcc;
        private static PluginData _mcPushup;
        private static PluginData _mcHac;
        private static byte _mcShoes;

        internal static void PatchMaker(Harmony harmony)
        {
            GameCompat.PatchMakerPlatform(harmony);

            try
            {
                MethodInfo load = typeof(ChaFileCoordinate).GetMethod("LoadFile", new Type[] { typeof(string) });
                if (load != null)
                {
                    harmony.Patch(load,
                        new HarmonyMethod(typeof(Loader).GetMethod("MakerCoordFileBefore", BindingFlags.Static | BindingFlags.NonPublic)),
                        new HarmonyMethod(typeof(Loader).GetMethod("MakerCoordFileAfter", BindingFlags.Static | BindingFlags.NonPublic)),
                        null,
                        new HarmonyMethod(typeof(Loader).GetMethod("MakerCoordFinalizer", BindingFlags.Static | BindingFlags.NonPublic)),
                        null);
                    Plugin.Log.LogInfo("maker patch ok: ChaFileCoordinate.LoadFile");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("maker patch ChaFileCoordinate.LoadFile failed: " + e.Message); }
        }

        /// <summary>
        /// v0.9.0 Maker 人物卡部分读取：复用与 Studio 完全一致的 BuildFilteredCharacterCard 合成过滤卡，
        /// 再通过原生 LoadFileLimited 载入一次，
        /// 确保 KKAPI.Maker.ChaFileControl_LoadLimitedPostHook 完整触发 KKABMX/Pushup/MaterialEditor/KSOX 重载！
        /// </summary>
        private static bool LoadMakerCharacterPartial(ChaControl ctrl, string path)
        {
            if (ctrl == null || ctrl.chaFile == null || string.IsNullOrEmpty(path) || !File.Exists(path))
                return false;

            byte origSex = ctrl.sex;
            ChaFileControl target = ctrl.chaFile;
            string beforePath = null;
            string filteredPath = null;
            LoadInProgress = true;
            try
            {
                if (!BuildFilteredCharacterCard(ctrl, path, out beforePath, out filteredPath))
                    return false;

                Plugin.Bypass = true;
                try
                {
                    DynamicBoneDataMerger.ClearAllLiveDbdeBeforeCharaReload(ctrl);
                    GameCompat.CallLoadFileLimitedAll(target, filteredPath, origSex);
                }
                finally { Plugin.Bypass = false; }

                // 注意：Illusion 原版 ChaFileControl.LoadFileLimited 结尾固定 return false（ldc.i4.0），
                // 必须以 GetLastErrorCode() == 0 判断是否成功！
                bool ok = target.GetLastErrorCode() == 0;
                if (ok)
                {
                    if (target.parameter != null && target.parameter.sex != origSex)
                        target.parameter.sex = origSex;
                    RestoreCharaFileName(target, path);
                    StatusMessage = "已部分读取人物卡: " + Path.GetFileName(path);
                }
                else
                {
                    StatusMessage = "人物卡读取失败: " + Path.GetFileName(path);
                }
                return ok;
            }
            catch (Exception e)
            {
                StatusMessage = "人物卡部分读取失败: " + e.Message;
                Plugin.Log.LogError("LoadMakerCharacterPartial failed: " + e);
                return false;
            }
            finally
            {
                LoadInProgress = false;
                MaterialEditBridge.ScheduleExpire(ctrl);
                TryDelete(beforePath);
                TryDelete(filteredPath);
            }
        }

        internal static bool HandleMakerLimitedBefore(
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
            try
            {
                if (Plugin.Bypass || Plugin.SkipMakerHooks) return true;
                if (!Plugin.Enabled.Value || !ReflectionUtil.InMakerNow()) return true;
                ContourHighlighter.Clear();
                ChaControl ctrl = ReflectionUtil.MakerChaCtrl();
                if (ctrl == null || ctrl.chaFile != __instance) return true;

                if (!Plugin.AnyCharacterSelected())
                {
                    StatusMessage = "没有勾选任何人物卡项目，未读取。";
                    __result = false;
                    return false;
                }

                // 全选始终零开销直通原生 LoadFileLimited（完整触发 KKAPI ChaFileControl_LoadLimitedPostHook！）
                if (Plugin.AllCharacterSelected())
                {
                    DynamicBoneDataMerger.ClearAllLiveDbdeBeforeCharaReload(ctrl);
                    face = true; body = true; hair = true; parameter = true; coordinate = true; extension = true;
                    StatusMessage = "已完整读取人物卡: " + Path.GetFileName(filename);
                    return true;
                }

                // 部分勾选：复用 Studio 合成引擎写出 filteredPath，再经原生 LoadFileLimited 载入触发全部 KKAPI 控制器
                __result = LoadMakerCharacterPartial(ctrl, filename);
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("HandleMakerLimitedBefore: " + e.Message);
                return true;
            }
        }

        private static bool MakerCoordFileBefore(ChaFileCoordinate __instance)
        {
            if (Plugin.SkipMakerHooks) return true;
            _makerCoordActive = false;
            try
            {
                if (!Plugin.Enabled.Value || !ReflectionUtil.InMakerNow()) return true;
                ContourHighlighter.Clear();
                ChaControl ctrl = ReflectionUtil.MakerChaCtrl();
                if (ctrl == null || ctrl.nowCoordinate != __instance) return true;
                if (!Plugin.AnyCoordinateSelected()) { StatusMessage = "没有勾选任何服装卡项目，未读取。"; return false; }

                bool[] loadKinds = GetLoadKindsArray();
                bool allKinds = true;
                for (int i = 0; i < loadKinds.Length; i++) if (!loadKinds[i]) allKinds = false;
                // v4.4.0：Maker 服装卡全选且非追加/无保留槽时零开销直通原生读取（同步清活体旧服装 DBDE）
                if (Plugin.AllCoordinateMainSelected() && !KeepAllSlotsFlag
                    && !AppendMode && allKinds && KeepSlots.Count == 0)
                {
                    DynamicBoneDataMerger.PruneLiveDbdeForFullCoordinateLoad(ctrl);
                    return true;
                }

                _mcClothes = __instance.clothes;
                _mcParts = __instance.accessory != null ? __instance.accessory.parts : null;
                _mcKcox = ExtendedSave.GetExtendedDataById(__instance, "KCOX");
                _mcBones = AbmxAndBustMerger.CaptureLiveCoordinateBones(ctrl);
                _mcPushup = ExtendedSave.GetExtendedDataById(__instance, AbmxAndBustMerger.PushupId);
                _mcHac = ExtendedSave.GetExtendedDataById(__instance, ExtDataMerger.HairAccId);
                _mcShoes = ctrl.fileStatus.shoesType;
                _makerCtrl = ctrl;

                bool[] keptClothes = GetKeptKindsArray(!Plugin.KClothes, loadKinds);
                bool keepAllAcc = KeepAllSlotsFlag || (!Plugin.KClothesAcc && !Plugin.KHairAcc);
                _mcEffClothesAcc = !keepAllAcc && Plugin.KClothesAcc;
                _mcEffHairAcc = !keepAllAcc && Plugin.KHairAcc;
                _mcKeptAcc = keepAllAcc ? null : AccessoryMerger.ComputeCoordinateKeptSlots(
                    _mcParts, Plugin.KClothesAcc, Plugin.KHairAcc, KeepSlots, KeepAllSlotsFlag, AppendMode);
                _mcDbde = DynamicBoneDataMerger.SnapshotAndPruneLiveCoordinateDbde(
                    ctrl, __instance, Plugin.KClothes, Plugin.KClothesBone, loadKinds, _mcEffClothesAcc, _mcEffHairAcc, _mcKeptAcc);
                MaterialEditBridge.Set(ctrl, _mcKeptAcc, null, keepAllAcc, !Plugin.KClothes, keptClothes);
                _makerCoordActive = true;
            }
            catch (Exception e) { Plugin.Log.LogWarning("maker coord before: " + e.Message); }
            return true;
        }

        private static void MakerCoordFileAfter(ChaFileCoordinate __instance)
        {
            if (Plugin.SkipMakerHooks) return;
            if (!_makerCoordActive) return;
            _makerCoordActive = false;
            try
            {
                if (!Plugin.Enabled.Value || !ReflectionUtil.InMakerNow()) return;
                ChaControl ctrl = ReflectionUtil.MakerChaCtrl();
                if (ctrl == null || ctrl.nowCoordinate != __instance) return;

                bool[] loadKinds = GetLoadKindsArray();
                ClothesMerger.MergeClothes(__instance.clothes, _mcClothes, !Plugin.KClothes, loadKinds, ctrl, _mcShoes);

                Dictionary<int, int> remapped = null;
                if (__instance.accessory != null)
                {
                    __instance.accessory.parts = AccessoryMerger.MergeCoordinateAccessories(
                        _mcParts, __instance.accessory.parts, Plugin.KClothesAcc, Plugin.KHairAcc,
                        KeepSlots, KeepAllSlotsFlag, AppendMode, out remapped);
                    MaterialEditBridge.SetRemappedSlots(ctrl, remapped);
                }

                if (!Plugin.KClothesOverlays)
                    ExtendedSave.SetExtendedDataById(__instance, "KCOX", _mcKcox);
                AbmxAndBustMerger.FilterCoordinateExtBones(__instance, _mcBones, Plugin.KBodyBone, Plugin.KClothesBone);
                DynamicBoneDataMerger.FilterCoordinateDynamicBoneData(
                    ctrl, __instance, _mcDbde, Plugin.KClothes, Plugin.KClothesBone, loadKinds,
                    _mcEffClothesAcc, _mcEffHairAcc, _mcKeptAcc, remapped, false);
                if (!Plugin.KHairAcc && !AppendMode)
                    ExtendedSave.SetExtendedDataById(__instance, ExtDataMerger.HairAccId, _mcHac);
                AbmxAndBustMerger.MergeCoordinatePushup(__instance, _mcPushup, !Plugin.KClothes, loadKinds);

                ReloadControllersForCoordinate(ctrl);
                AbmxAndBustMerger.ApplyPreservedLiveCoordinateBones(ctrl, _mcBones, Plugin.KBodyBone, Plugin.KClothesBone);
            }
            catch (Exception e) { Plugin.Log.LogError("maker coord after: " + e); }
            finally { MaterialEditBridge.ScheduleExpire(_makerCtrl); }
        }

        private static Exception MakerCoordFinalizer(Exception __exception)
        {
            if (_makerCoordActive)
            {
                _makerCoordActive = false;
                MaterialEditBridge.ScheduleExpire(_makerCtrl);
            }
            return __exception;
        }

        // ------------------------------------------------------------ 辅助

        internal static string DescribeSet1Based(HashSet<int> set)
        {
            if (set == null || set.Count == 0) return "无";
            List<int> list = new List<int>(set);
            list.Sort();
            return JoinSlots1Based(list.ToArray());
        }

        internal static string JoinSlots1Based(int[] slots)
        {
            if (slots == null || slots.Length == 0) return "无";
            string s = "";
            for (int i = 0; i < slots.Length; i++)
            {
                if (i > 0) s += ", ";
                s += (slots[i] + 1).ToString();
            }
            return s;
        }

        private static string NewTempPath()
        {
            string dir = Path.Combine(Path.Combine(Paths.BepInExRootPath, "cache"), "StudioPartialLoad");
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, "sl_" + Guid.NewGuid().ToString("N") + ".png");
        }

        private static void TryDelete(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
