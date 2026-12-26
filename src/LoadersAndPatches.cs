using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        // 1 级撤销快照：人物卡使用临时完整角色卡；服装卡使用纯内存单套装快照（零写盘）；手动移除饰品使用单槽快照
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

        internal sealed class CoordinateUndoSnapshot
        {
            public OCIChar Target;
            public ChaControl Ctrl;
            public int CoordIdx;
            public string Label;
            public ChaFileCoordinate SavedCoord;
            public byte SavedShoesType;
            public bool[] SavedShowAccessory;
            public AbmxAndBustMerger.CoordBoneSnapshot SavedBones;
        }

        private static string _undoPath;
        private static OCIChar _undoTarget;
        private static string _undoLabel;
        private static AccessoryUndoSnapshot _accUndo;
        private static CoordinateUndoSnapshot _coordUndo;

        internal static bool HasUndo
        {
            get
            {
                if (_accUndo != null && _accUndo.Ctrl != null && _accUndo.SavedParts != null && _accUndo.SavedParts.Count > 0)
                    return true;
                if (_coordUndo != null && _coordUndo.Target != null && _coordUndo.Ctrl != null && _coordUndo.SavedCoord != null)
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

        private static void SaveCoordinateUndoSnapshot(CoordinateUndoSnapshot snap)
        {
            if (snap == null || snap.Target == null || snap.Ctrl == null || snap.SavedCoord == null) return;
            ClearUndoSnapshot();
            _coordUndo = snap;
        }

        internal static void ClearUndoSnapshot()
        {
            TryDelete(_undoPath);
            _undoPath = null;
            _undoTarget = null;
            _undoLabel = null;
            _accUndo = null;
            _coordUndo = null;
        }

        internal static void PerformUndo()
        {
            if (_accUndo != null)
            {
                PerformAccessoryUndo();
                return;
            }
            if (_coordUndo != null)
            {
                PerformCoordinateUndo();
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

        /// <summary>
        /// v0.11.2 轻量纯内存单套装快照：仅深拷贝当前套装与单套装 ExtendedData（不触发 SaveCharaFile / DBDE.RefreshBoneList / Pushup 协程），
        /// 既用于单次撤销，也为部分读取提供真实的活体 KCOX / Pushup / HAC 基准。
        /// </summary>
        private static CoordinateUndoSnapshot CaptureLiveCoordinateSnapshot(OCIChar ch, ChaControl ctrl, string label)
        {
            if (ctrl == null || ctrl.nowCoordinate == null) return null;
            try
            {
                ChaFileCoordinate current = ctrl.nowCoordinate;
                ChaFileCoordinate savedCoord = CloneCoordinateDeep(current);
                FireCoordinateSaved(ctrl, savedCoord);

                CoordinateUndoSnapshot snap = new CoordinateUndoSnapshot();
                snap.Target = ch;
                snap.Ctrl = ctrl;
                snap.CoordIdx = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;
                snap.Label = label;
                snap.SavedCoord = savedCoord;
                snap.SavedShoesType = ctrl.fileStatus != null ? ctrl.fileStatus.shoesType : (byte)0;
                if (ctrl.fileStatus != null && ctrl.fileStatus.showAccessory != null)
                {
                    bool[] sa = ctrl.fileStatus.showAccessory;
                    snap.SavedShowAccessory = new bool[sa.Length];
                    Array.Copy(sa, snap.SavedShowAccessory, sa.Length);
                }
                snap.SavedBones = AbmxAndBustMerger.CaptureLiveCoordinateBones(ctrl);
                return snap;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("CaptureLiveCoordinateSnapshot failed: " + e.Message);
                return null;
            }
        }

        private static ChaFileCoordinate CloneCoordinateDeep(ChaFileCoordinate src)
        {
            ChaFileCoordinate copy = new ChaFileCoordinate();
            if (src == null) return copy;
            try
            {
                byte[] raw = src.SaveBytes();
                if (raw != null && raw.Length > 0) copy.LoadBytes(raw, copy.loadVersion);
            }
            catch
            {
                if (src.clothes != null) copy.clothes = src.clothes;
            }
            copy.coordinateName = src.coordinateName;
            SetCoordinateFileName(copy, src.coordinateFileName);

            if (src.accessory != null && src.accessory.parts != null)
            {
                int n = src.accessory.parts.Length;
                ChaFileAccessory.PartsInfo[] parts = new ChaFileAccessory.PartsInfo[n];
                for (int i = 0; i < n; i++) parts[i] = AccessoryMerger.ClonePartsInfo(src.accessory.parts[i]);
                if (copy.accessory == null) copy.accessory = new ChaFileAccessory();
                copy.accessory.parts = parts;
            }
            return copy;
        }

        private static void PerformCoordinateUndo()
        {
            CoordinateUndoSnapshot snap = _coordUndo;
            _coordUndo = null;
            if (snap == null || snap.Target == null || snap.Ctrl == null || snap.Ctrl.nowCoordinate == null || snap.SavedCoord == null)
            {
                StatusMessage = "原角色已失效，无法撤销服装卡读取。";
                return;
            }

            OCIChar ch = snap.Target;
            ChaControl ctrl = snap.Ctrl;
            int curCoord = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;
            if (curCoord != snap.CoordIdx)
            {
                StatusMessage = "当前已切换至其他套装，请切回原套装后再撤销。";
                _coordUndo = snap;
                return;
            }

            LoadInProgress = true;
            Plugin.Bypass = true;
            try
            {
                ContourHighlighter.Clear();
                MaterialEditBridge.ClearImmediate(ctrl);
                DynamicBoneDataMerger.PruneLiveDbdeForFullCoordinateLoad(ctrl);

                ChaFileCoordinate current = ctrl.nowCoordinate;
                ChaFileCoordinate restored = CloneCoordinateDeep(snap.SavedCoord);
                current.clothes = restored.clothes;
                if (current.accessory == null) current.accessory = new ChaFileAccessory();
                current.accessory.parts = restored.accessory != null ? restored.accessory.parts : new ChaFileAccessory.PartsInfo[20];
                current.enableMakeup = restored.enableMakeup;
                current.makeup = restored.makeup;
                current.coordinateName = restored.coordinateName;
                SetCoordinateFileName(current, restored.coordinateFileName);

                if (ctrl.fileStatus != null)
                {
                    ctrl.fileStatus.shoesType = snap.SavedShoesType;
                    if (snap.SavedShowAccessory != null)
                    {
                        bool[] sa = new bool[snap.SavedShowAccessory.Length];
                        Array.Copy(snap.SavedShowAccessory, sa, sa.Length);
                        ctrl.fileStatus.showAccessory = sa;
                    }
                }

                CopyAllCoordinateExtendedData(snap.SavedCoord, current);

                int slots = current.accessory.parts != null ? current.accessory.parts.Length : 20;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, slots);
                MoreAccessoriesCompat.SyncArrays(ctrl);

                // 与原生 OCIChar.LoadClothesFile 保持一致：先触发 OnCoordinateBeingLoaded 更新全部控制器与骨骼，再 AssignCoordinate + Reload
                FireCoordinateLoaded(ctrl);
                AbmxAndBustMerger.RestoreAllLiveCoordinateBones(ctrl, snap.SavedBones);

                ctrl.AssignCoordinate((ChaFileDefine.CoordinateType)curCoord);
                int postSlots = ctrl.nowCoordinate != null && ctrl.nowCoordinate.accessory != null && ctrl.nowCoordinate.accessory.parts != null
                    ? ctrl.nowCoordinate.accessory.parts.Length : slots;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, postSlots);
                MoreAccessoriesCompat.SyncArrays(ctrl);

                ctrl.Reload(false, true, true, true);
                GameCompat.FinalizeStudioCoordinateLoad(ch);
                SkirtPhysicsFixer.OnAfterReload(ch);
                if (ReflectionUtil.InStudioNow())
                    Studio.Studio.Instance.StartCoroutine(ClothesMerger.EnsureClothesVisible(ctrl));
                MoreAccessoriesCompat.RefreshNativeUI();

                StatusMessage = "已撤销上次读取 (" + snap.Label + ")。";
                Plugin.Log.LogInfo("Lightweight coordinate undo restored: " + snap.Label);
            }
            catch (Exception e)
            {
                StatusMessage = "撤销失败: " + e.Message;
                Plugin.Log.LogError("Lightweight coordinate undo failed: " + e);
            }
            finally
            {
                Plugin.Bypass = false;
                LoadInProgress = false;
                PartialLoadWindow.InvalidateSlotCache();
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

        // ------------------------------------------------------------ Studio 服装卡读取（v0.11.4 回归原生 LoadClothesFile + 纯内存单套装撤销）

        private static void ClearCoordinateExtendedData(ChaFileCoordinate coord)
        {
            if (coord == null) return;
            try
            {
                Dictionary<string, PluginData> dict = ExtendedSave.GetAllExtendedData(coord);
                if (dict == null || dict.Count == 0) return;
                List<string> keys = new List<string>(dict.Keys);
                for (int i = 0; i < keys.Count; i++)
                    ExtendedSave.SetExtendedDataById(coord, keys[i], null);
            }
            catch { }
        }

        private static void CopyAllCoordinateExtendedData(ChaFileCoordinate src, ChaFileCoordinate dst)
        {
            if (dst == null) return;
            ClearCoordinateExtendedData(dst);
            if (src == null) return;
            try
            {
                Dictionary<string, PluginData> dict = ExtendedSave.GetAllExtendedData(src);
                if (dict == null) return;
                foreach (KeyValuePair<string, PluginData> kv in dict)
                {
                    if (kv.Key == "moreAccessories"
                        || kv.Key == "com.bepis.sideloader.universalautoresolver"
                        || kv.Key == "EC.Core.Sideloader.UniversalAutoResolver")
                        continue;
                    ExtendedSave.SetExtendedDataById(dst, kv.Key, kv.Value);
                }
            }
            catch { }
        }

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

            // 读卡前预扩容 showAccessory，防止 20+ 槽服装卡首次加载时 MoreAccessories 越界崩溃
            ChaFileAccessory.PartsInfo[] origParts = current.accessory != null ? current.accessory.parts : null;
            try
            {
                int cardExtra = MoreAccessoriesCompat.ReadCardExtraCount(path);
                int needSlots = 20 + cardExtra;
                if (AppendMode && origParts != null) needSlots += origParts.Length;
                if (origParts != null && origParts.Length > needSlots) needSlots = origParts.Length;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, needSlots);
            }
            catch (Exception e) { Plugin.Log.LogWarning("MoreAccessories compat pre: " + e.Message); }

            bool pureNative = Plugin.AllCoordinateMainSelected() && !KeepAllSlotsFlag
                && !AppendMode && allKinds && KeepSlots.Count == 0;

            Stopwatch swTotal = Stopwatch.StartNew();

            if (pureNative)
            {
                // 全选直通：纯内存单套装快照（零 SaveCharaFile / 零 20~50 MB 写盘）+ 走原生 LoadClothesFile
                CoordinateUndoSnapshot nativeSnap = CaptureLiveCoordinateSnapshot(ch, ctrl, "服装卡:" + Path.GetFileName(path));
                if (nativeSnap != null) SaveCoordinateUndoSnapshot(nativeSnap);
                DynamicBoneDataMerger.PruneLiveDbdeForFullCoordinateLoad(ctrl);
                StatusMessage = "已完整读取服装卡: " + Path.GetFileName(path);
                Plugin.Log.LogInfo("Coordinate full-load passthrough: " + Path.GetFileName(path)
                    + " (undoSnap=" + swTotal.ElapsedMilliseconds + "ms)");
                return true;
            }

            LoadInProgress = true;
            try
            {
                // 1) 纯内存单套装快照（零写盘，同时作为深拷贝 before 基准，防止原生读卡原地篡改旧引用）
                long t0 = swTotal.ElapsedMilliseconds;
                CoordinateUndoSnapshot snap = CaptureLiveCoordinateSnapshot(ch, ctrl, "服装卡:" + Path.GetFileName(path));
                if (snap != null) SaveCoordinateUndoSnapshot(snap);
                ChaFileCoordinate beforeCoord = snap != null ? snap.SavedCoord : CloneCoordinateDeep(current);
                ChaFileClothes beforeClothes = beforeCoord != null ? beforeCoord.clothes : current.clothes;
                ChaFileAccessory.PartsInfo[] beforeParts = (beforeCoord != null && beforeCoord.accessory != null)
                    ? beforeCoord.accessory.parts : origParts;
                int beforeLen = beforeParts != null ? beforeParts.Length : 20;
                PluginData beforeKcox = beforeCoord != null ? ExtendedSave.GetExtendedDataById(beforeCoord, "KCOX") : null;
                PluginData beforePushup = beforeCoord != null ? ExtendedSave.GetExtendedDataById(beforeCoord, AbmxAndBustMerger.PushupId) : null;
                PluginData beforeHac = beforeCoord != null ? ExtendedSave.GetExtendedDataById(beforeCoord, ExtDataMerger.HairAccId) : null;
                AbmxAndBustMerger.CoordBoneSnapshot beforeBones = snap != null
                    ? snap.SavedBones : AbmxAndBustMerger.CaptureLiveCoordinateBones(ctrl);
                byte beforeShoes = snap != null ? snap.SavedShoesType : (ctrl.fileStatus != null ? ctrl.fileStatus.shoesType : (byte)0);
                long tSnap = swTotal.ElapsedMilliseconds - t0;

                bool[] keptClothes = GetKeptKindsArray(!Plugin.KClothes, loadKinds);
                bool effClothesAcc = !keepAllAcc && Plugin.KClothesAcc;
                bool effHairAcc = !keepAllAcc && Plugin.KHairAcc;
                HashSet<int> preKeptAcc = keepAllAcc ? null : AccessoryMerger.ComputeCoordinateKeptSlots(
                    beforeParts, Plugin.KClothesAcc, Plugin.KHairAcc, KeepSlots, KeepAllSlotsFlag, AppendMode);
                DynamicBoneDataMerger.LiveCoordDbdeSnapshot beforeDbde = DynamicBoneDataMerger.SnapshotAndPruneLiveCoordinateDbde(
                    ctrl, current, Plugin.KClothes, Plugin.KClothesBone, loadKinds, effClothesAcc, effHairAcc, preKeptAcc);
                MaterialEditBridge.Set(ctrl, preKeptAcc, null, keepAllAcc, !Plugin.KClothes, keptClothes);

                // 2) 走 100% 原生 OCIChar.LoadClothesFile（保证 KKPE / Sideloader / MoreAccessories / ChangeAccessoryParent / 第三方扩展全部准确运行）
                long t1 = swTotal.ElapsedMilliseconds;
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
                long tNative = swTotal.ElapsedMilliseconds - t1;

                // 3) 在原生加载结果上按勾选精确合并服装 / 饰品 / 扩展数据（此时 partsOfHead 与 parentKey 已由游戏原生算准）
                long t2 = swTotal.ElapsedMilliseconds;
                if (!Plugin.KClothes && beforeClothes != null)
                {
                    current.clothes = beforeClothes;
                    if (ctrl.fileStatus != null) ctrl.fileStatus.shoesType = beforeShoes;
                }
                else
                {
                    ClothesMerger.MergeClothes(current.clothes, beforeClothes, !Plugin.KClothes, loadKinds, ctrl, beforeShoes);
                }

                Dictionary<int, int> remapped = null;
                HashSet<int> takenSrcAcc = new HashSet<int>();
                if (current.accessory != null)
                {
                    ChaFileAccessory.PartsInfo[] cardParts = current.accessory.parts;
                    if (!keepAllAcc)
                    {
                        takenSrcAcc = AccessoryMerger.ComputeCoordinateTakenSrcSlots(
                            cardParts, Plugin.KClothesAcc, Plugin.KHairAcc, KeepSlots, KeepAllSlotsFlag, AppendMode);
                        current.accessory.parts = AccessoryMerger.MergeCoordinateAccessories(
                            beforeParts, cardParts, Plugin.KClothesAcc, Plugin.KHairAcc,
                            KeepSlots, KeepAllSlotsFlag, AppendMode, out remapped);
                        MaterialEditBridge.SetTakenSrcAccSlots(ctrl, takenSrcAcc);
                        MaterialEditBridge.SetRemappedSlots(ctrl, remapped);
                    }
                    else if (beforeParts != null)
                    {
                        current.accessory.parts = beforeParts;
                    }
                }

                if (!Plugin.KClothesOverlays)
                    ExtendedSave.SetExtendedDataById(current, "KCOX", beforeKcox);
                AbmxAndBustMerger.FilterCoordinateExtBones(current, beforeBones, Plugin.KBodyBone, Plugin.KClothesBone);
                DynamicBoneDataMerger.FilterCoordinateDynamicBoneData(
                    ctrl, current, beforeDbde, Plugin.KClothes, Plugin.KClothesBone, loadKinds,
                    effClothesAcc, effHairAcc, preKeptAcc, remapped, true);
                PluginData cardHac = ExtendedSave.GetExtendedDataById(current, ExtDataMerger.HairAccId);
                ExtDataMerger.MergeCoordinateHac(current, beforeHac, cardHac, effHairAcc, preKeptAcc, takenSrcAcc, remapped);
                AbmxAndBustMerger.MergeCoordinatePushup(current, beforePushup, !Plugin.KClothes, loadKinds);
                long tMerge = swTotal.ElapsedMilliseconds - t2;

                // 4) 保持原生顺序：先触发 OnCoordinateBeingLoaded + 同步应用保留骨骼（不置 NeedsFullRefresh），再 AssignCoordinate + Reload
                long t3 = swTotal.ElapsedMilliseconds;
                FireCoordinateLoaded(ctrl);
                AbmxAndBustMerger.ApplyPreservedLiveCoordinateBones(ctrl, beforeBones, Plugin.KBodyBone, Plugin.KClothesBone);
                long tCtrl = swTotal.ElapsedMilliseconds - t3;

                ChaFileDefine.CoordinateType type = (ChaFileDefine.CoordinateType)(ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0);
                int mergedSlots = current.accessory != null && current.accessory.parts != null ? current.accessory.parts.Length : 20;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, mergedSlots);
                ctrl.AssignCoordinate(type);
                int postSlots = ctrl.nowCoordinate != null && ctrl.nowCoordinate.accessory != null && ctrl.nowCoordinate.accessory.parts != null
                    ? ctrl.nowCoordinate.accessory.parts.Length : mergedSlots;
                MoreAccessoriesCompat.EnsureShowAccessoryCapacity(ctrl, postSlots);
                MoreAccessoriesCompat.SyncArrays(ctrl);

                long t4 = swTotal.ElapsedMilliseconds;
                ctrl.Reload(false, true, true, true);
                GameCompat.FinalizeStudioCoordinateLoad(ch);
                SkirtPhysicsFixer.OnAfterReload(ch);
                if (ReflectionUtil.InStudioNow())
                    Studio.Studio.Instance.StartCoroutine(ClothesMerger.EnsureClothesVisible(ctrl));
                MoreAccessoriesCompat.RefreshNativeUI();
                long tReload = swTotal.ElapsedMilliseconds - t4;

                int keptCnt = preKeptAcc != null ? preKeptAcc.Count : beforeLen;
                int remapCnt = remapped != null ? remapped.Count : 0;
                StatusMessage = "已部分读取服装卡: " + Path.GetFileName(path);
                Plugin.Log.LogInfo("Coordinate native-merge: clothes=" + Plugin.KClothes
                    + " kcox=" + Plugin.KClothesOverlays + " cAcc=" + Plugin.KClothesAcc
                    + " hAcc=" + Plugin.KHairAcc + " bodyBone=" + Plugin.KBodyBone
                    + " clothBone=" + Plugin.KClothesBone + " append=" + AppendMode
                    + " acc=" + beforeLen + "->" + postSlots + "(kept=" + keptCnt + ",taken=" + takenSrcAcc.Count + ",remap=" + remapCnt + ")"
                    + " | " + swTotal.ElapsedMilliseconds + "ms (snap=" + tSnap
                    + " native=" + tNative + " merge=" + tMerge + " ctrl=" + tCtrl + " reload=" + tReload + ")");
            }
            catch (Exception e)
            {
                StatusMessage = "服装卡回滚失败: " + e.Message;
                Plugin.Log.LogError("coordinate merge failed: " + e);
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

        private static void SetCoordinateFileName(ChaFileCoordinate coord, string fileName)
        {
            if (coord == null) return;
            try
            {
                PropertyInfo fp = typeof(ChaFileCoordinate).GetProperty("coordinateFileName",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fp != null) fp.SetValue(coord, fileName ?? string.Empty, null);
            }
            catch { }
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

        // ------------------------------------------------------------ 控制器定向刷新（KKAPI 统一通道）

        private static bool _kkapiResolved;
        private static MethodInfo _kkapiOnCoordSaved;
        private static MethodInfo _kkapiOnCoordLoaded;

        private static void EnsureKkapiCoordMethods()
        {
            if (_kkapiResolved) return;
            _kkapiResolved = true;
            try
            {
                Type apiType = ReflectionUtil.FindLoadedType("KKAPI.Chara.CharacterApi");
                if (apiType == null) return;
                Type[] sig = new Type[] { typeof(ChaControl), typeof(ChaFileCoordinate) };
                _kkapiOnCoordSaved = apiType.GetMethod("OnCoordinateBeingSaved",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, sig, null);
                _kkapiOnCoordLoaded = apiType.GetMethod("OnCoordinateBeingLoaded",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, sig, null);
            }
            catch (Exception e) { Plugin.Log.LogDebug("EnsureKkapiCoordMethods: " + e.Message); }
        }

        /// <summary>直接调用 KKAPI.CharacterApi.OnCoordinateBeingSaved(ctrl, coord) 捕获单套装全部插件扩展数据（Studio/Maker 通用）。</summary>
        private static void FireCoordinateSaved(ChaControl ctrl, ChaFileCoordinate coord)
        {
            if (ctrl == null || coord == null) return;
            EnsureKkapiCoordMethods();
            if (_kkapiOnCoordSaved != null)
            {
                try
                {
                    _kkapiOnCoordSaved.Invoke(null, new object[] { ctrl, coord });
                    return;
                }
                catch (Exception e) { Plugin.Log.LogWarning("FireCoordinateSaved KKAPI: " + e.Message); }
            }
            try
            {
                Component[] comps = ctrl.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c == null || !IsCharaController(c.GetType())) continue;
                    MethodInfo m = c.GetType().GetMethod("OnCoordinateBeingSaved",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null, new Type[] { typeof(ChaFileCoordinate) }, null);
                    if (m != null)
                    {
                        try { m.Invoke(c, new object[] { coord }); }
                        catch { }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("FireCoordinateSaved fallback: " + e.Message); }
        }

        /// <summary>单次触发 KKAPI.CharacterApi.OnCoordinateBeingLoaded(ctrl, nowCoordinate)，完整覆盖 1 参(Pushup) 与 2 参控制器。</summary>
        private static void FireCoordinateLoaded(ChaControl ctrl)
        {
            if (ctrl == null || ctrl.nowCoordinate == null) return;
            EnsureKkapiCoordMethods();
            if (_kkapiOnCoordLoaded != null)
            {
                try
                {
                    _kkapiOnCoordLoaded.Invoke(null, new object[] { ctrl, ctrl.nowCoordinate });
                    return;
                }
                catch (Exception e) { Plugin.Log.LogWarning("FireCoordinateLoaded KKAPI: " + e.Message); }
            }
            try
            {
                Component[] comps = ctrl.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c == null || !IsCharaController(c.GetType())) continue;
                    MethodInfo mInt = c.GetType().GetMethod("OnCoordinateBeingLoadedInternal",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null, new Type[] { typeof(ChaFileCoordinate) }, null);
                    if (mInt != null)
                    {
                        try { mInt.Invoke(c, new object[] { ctrl.nowCoordinate }); }
                        catch (Exception e2) { Plugin.Log.LogWarning("coord reload " + c.GetType().Name + ": " + e2.Message); }
                        continue;
                    }
                    MethodInfo m2 = c.GetType().GetMethod("OnCoordinateBeingLoaded",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null, new Type[] { typeof(ChaFileCoordinate), typeof(bool) }, null);
                    if (m2 != null)
                    {
                        try { m2.Invoke(c, new object[] { ctrl.nowCoordinate, false }); }
                        catch (Exception e2) { Plugin.Log.LogWarning("coord reload " + c.GetType().Name + ": " + e2.Message); }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("FireCoordinateLoaded fallback: " + e.Message); }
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

        // ------------------------------------------------------------ Maker (Koikatu.exe / KoikatsuSunshine.exe)

        private static bool _makerCoordActive;
        private static ChaControl _makerCtrl;
        private static ChaFileClothes _mcClothes;
        private static ChaFileAccessory.PartsInfo[] _mcParts;
        private static PluginData _mcKcox;
        private static AbmxAndBustMerger.CoordBoneSnapshot _mcBones;
        private static PluginData _mcPushup;
        private static PluginData _mcHac;
        private static byte _mcShoes;
        private static bool _mcEffClothesAcc;
        private static bool _mcEffHairAcc;
        private static HashSet<int> _mcKeptAcc;
        private static DynamicBoneDataMerger.LiveCoordDbdeSnapshot _mcDbde;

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
                    Plugin.Log.LogInfo("maker patch ok: ChaFileCoordinate.LoadFile (native-merge)");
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
                if (Plugin.AllCoordinateMainSelected() && !KeepAllSlotsFlag
                    && !AppendMode && allKinds && KeepSlots.Count == 0)
                {
                    DynamicBoneDataMerger.PruneLiveDbdeForFullCoordinateLoad(ctrl);
                    return true;
                }

                ChaFileCoordinate beforeClone = CloneCoordinateDeep(__instance);
                _mcClothes = beforeClone != null ? beforeClone.clothes : __instance.clothes;
                _mcParts = (beforeClone != null && beforeClone.accessory != null)
                    ? beforeClone.accessory.parts
                    : (__instance.accessory != null ? __instance.accessory.parts : null);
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
                bool keepAllAcc = KeepAllSlotsFlag || (!Plugin.KClothesAcc && !Plugin.KHairAcc);
                ClothesMerger.MergeClothes(__instance.clothes, _mcClothes, !Plugin.KClothes, loadKinds, ctrl, _mcShoes);

                Dictionary<int, int> remapped = null;
                HashSet<int> takenSrcAcc = new HashSet<int>();
                if (__instance.accessory != null)
                {
                    if (!keepAllAcc)
                    {
                        takenSrcAcc = AccessoryMerger.ComputeCoordinateTakenSrcSlots(
                            __instance.accessory.parts, Plugin.KClothesAcc, Plugin.KHairAcc, KeepSlots, KeepAllSlotsFlag, AppendMode);
                        __instance.accessory.parts = AccessoryMerger.MergeCoordinateAccessories(
                            _mcParts, __instance.accessory.parts, Plugin.KClothesAcc, Plugin.KHairAcc,
                            KeepSlots, KeepAllSlotsFlag, AppendMode, out remapped);
                        MaterialEditBridge.SetTakenSrcAccSlots(ctrl, takenSrcAcc);
                        MaterialEditBridge.SetRemappedSlots(ctrl, remapped);
                    }
                    else if (_mcParts != null)
                    {
                        __instance.accessory.parts = _mcParts;
                    }
                }

                if (!Plugin.KClothesOverlays)
                    ExtendedSave.SetExtendedDataById(__instance, "KCOX", _mcKcox);
                AbmxAndBustMerger.FilterCoordinateExtBones(__instance, _mcBones, Plugin.KBodyBone, Plugin.KClothesBone);
                DynamicBoneDataMerger.FilterCoordinateDynamicBoneData(
                    ctrl, __instance, _mcDbde, Plugin.KClothes, Plugin.KClothesBone, loadKinds,
                    _mcEffClothesAcc, _mcEffHairAcc, _mcKeptAcc, remapped, false);
                PluginData cardHac = ExtendedSave.GetExtendedDataById(__instance, ExtDataMerger.HairAccId);
                ExtDataMerger.MergeCoordinateHac(__instance, _mcHac, cardHac, _mcEffHairAcc, _mcKeptAcc, takenSrcAcc, remapped);
                AbmxAndBustMerger.MergeCoordinatePushup(__instance, _mcPushup, !Plugin.KClothes, loadKinds);

                FireCoordinateLoaded(ctrl);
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
