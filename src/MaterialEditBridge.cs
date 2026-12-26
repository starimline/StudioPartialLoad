using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// 服装卡/人物卡读取时保值锁定饰品、保留服装部位与顺位后移饰品的 MaterialEditor 材质条目。
    /// 修复 P0 #7：
    /// - RemoveAfterLoad 补齐 || ticket.AllAccessories；
    /// - 支持按 9 个服装部位精确保值（不再只支持整套）；
    /// - 支持顺位后移饰品的 Slot 槽号重映射；
    /// - Clear() 改为标记过期时间（3s），防止异步协程晚到时票据已被提前清空。
    /// </summary>
    internal static class MaterialEditBridge
    {
        private sealed class Ticket
        {
            public readonly HashSet<int> Slots = new HashSet<int>();
            public bool AllAccessories;
            public bool AllClothes;
            public bool[] KeptClothes;
            public HashSet<int> TakenSrcAccSlots;
            public Dictionary<int, int> RemappedAccSlots;
            public float CreatedTime;
            public float ExpireAt;
        }

        private static readonly Dictionary<int, Ticket> Tickets = new Dictionary<int, Ticket>();
        private static readonly Dictionary<int, List<KeyValuePair<FieldInfo, object>>> Captured
            = new Dictionary<int, List<KeyValuePair<FieldInfo, object>>>();

        private static string[] Lists { get { return GameCompat.MeListKeys; } }

        private static bool _patched;
        private static int _ticks;

        internal static void EnsurePatchedNow()
        {
            _ticks = 0;
            EnsurePatched();
        }

        /// <summary>标记当前票据将在 2.5 秒后自然失效，兼顾异步协程回插且不污染后续原生读取。</summary>
        internal static void ScheduleExpire(ChaControl ctrl)
        {
            if (ctrl == null) return;
            Ticket t;
            if (Tickets.TryGetValue(ctrl.GetInstanceID(), out t))
                t.ExpireAt = Time.realtimeSinceStartup + 2.5f;
        }

        internal static void ClearImmediate(ChaControl ctrl)
        {
            if (ctrl == null) return;
            int id = ctrl.GetInstanceID();
            Tickets.Remove(id);
            Captured.Remove(id);
        }

        internal static void Set(
            ChaControl ctrl,
            HashSet<int> locks,
            HashSet<int> keep,
            bool allAccessories,
            bool allClothes,
            bool[] keptClothes)
        {
            if (ctrl == null) return;
            int id = ctrl.GetInstanceID();
            Captured.Remove(id);
            Ticket t = new Ticket();
            if (locks != null) t.Slots.UnionWith(locks);
            if (keep != null) t.Slots.UnionWith(keep);
            t.AllAccessories = allAccessories;
            t.AllClothes = allClothes;
            t.KeptClothes = keptClothes;
            t.CreatedTime = Time.realtimeSinceStartup;
            t.ExpireAt = t.CreatedTime + 10f;
            Tickets[id] = t;
            Plugin.Log.LogInfo("ME ticket id=" + id + " slots=" + t.Slots.Count
                + " allAcc=" + allAccessories + " allClothes=" + allClothes);
        }

        internal static void SetRemappedSlots(ChaControl ctrl, Dictionary<int, int> remapped)
        {
            if (ctrl == null || remapped == null || remapped.Count == 0) return;
            Ticket t;
            if (Tickets.TryGetValue(ctrl.GetInstanceID(), out t))
                t.RemappedAccSlots = remapped;
        }

        /// <summary>记录本次服装卡读取中真正采纳的新卡源饰品槽集合，用于在槽号重映射前先剔除未勾选的新卡饰品材质。</summary>
        internal static void SetTakenSrcAccSlots(ChaControl ctrl, HashSet<int> takenSrcSlots)
        {
            if (ctrl == null || takenSrcSlots == null) return;
            Ticket t;
            if (Tickets.TryGetValue(ctrl.GetInstanceID(), out t))
                t.TakenSrcAccSlots = takenSrcSlots;
        }

        internal static void EnsurePatched()
        {
            if (_patched) return;
            _ticks++;
            if (_ticks % 120 != 1) return;
            if (_ticks > 600) { _patched = true; return; }
            try
            {
                Type type = ReflectionUtil.FindLoadedType("KK_Plugins.MaterialEditor.MaterialEditorCharaController");
                if (type == null) return;
                MethodInfo m = type.GetMethod("LoadCoordinateExtSaveData",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null)
                {
                    _patched = true;
                    Plugin.Log.LogWarning("MaterialEditor: LoadCoordinateExtSaveData not found.");
                    return;
                }
                Plugin.HarmonyInst.Patch(m,
                    new HarmonyMethod(typeof(MaterialEditBridge).GetMethod("ExtSaveBefore", BindingFlags.Static | BindingFlags.NonPublic)),
                    new HarmonyMethod(typeof(MaterialEditBridge).GetMethod("ExtSaveAfter", BindingFlags.Static | BindingFlags.NonPublic)),
                    null, null, null);
                _patched = true;
                Plugin.Log.LogInfo("MaterialEditor: locked material preservation patch installed.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("MaterialEditor patch: " + e.Message); }
        }

        private static ChaControl Resolve(object controller)
        {
            try
            {
                PropertyInfo p = controller.GetType().GetProperty("ChaControl",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return p != null ? p.GetValue(controller, null) as ChaControl : null;
            }
            catch { return null; }
        }

        private static object GetField(object obj, string name)
        {
            if (obj == null) return null;
            FieldInfo f = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return f != null ? f.GetValue(obj) : null;
        }

        private static void SetField(object obj, string name, object val)
        {
            if (obj == null) return;
            FieldInfo f = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) f.SetValue(obj, val);
        }

        private static int ToInt(object v, int fallback)
        {
            try { return v == null ? fallback : Convert.ToInt32(v); }
            catch { return fallback; }
        }

        private static bool IsKeptClothingSlot(Ticket t, int slot)
        {
            if (t == null) return false;
            if (t.AllClothes) return true;
            if (t.KeptClothes != null && slot >= 0 && slot < t.KeptClothes.Length)
                return t.KeptClothes[slot];
            return false;
        }

        private static void ExtSaveBefore(object __instance)
        {
            try
            {
                if (Tickets.Count == 0 || __instance == null) return;
                ChaControl ctrl = Resolve(__instance);
                if (ctrl == null) return;
                int id = ctrl.GetInstanceID();
                Ticket t;
                if (!Tickets.TryGetValue(id, out t)) return;
                if (Time.realtimeSinceStartup > t.ExpireAt)
                {
                    Tickets.Remove(id);
                    Captured.Remove(id);
                    return;
                }
                if (Captured.ContainsKey(id)) return;

                int curCoord = -1;
                try
                {
                    PropertyInfo cip = __instance.GetType().GetProperty("CurrentCoordinateIndex",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (cip != null) curCoord = ToInt(cip.GetValue(__instance, null), -1);
                }
                catch { }

                List<KeyValuePair<FieldInfo, object>> cap = new List<KeyValuePair<FieldInfo, object>>();
                Type type = __instance.GetType();
                for (int i = 0; i < Lists.Length; i++)
                {
                    FieldInfo f = type.GetField(Lists[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f == null) continue;
                    IList list = f.GetValue(__instance) as IList;
                    if (list == null) continue;
                    for (int j = 0; j < list.Count; j++)
                    {
                        object item = list[j];
                        int coord = ToInt(GetField(item, "CoordinateIndex"), -1);
                        if (curCoord >= 0 && coord != curCoord) continue;
                        string ot = Convert.ToString(GetField(item, "ObjectType"));
                        int slot = ToInt(GetField(item, "Slot"), -1);
                        if (ot == "Accessory")
                        {
                            if (t.AllAccessories || t.Slots.Contains(slot))
                                cap.Add(new KeyValuePair<FieldInfo, object>(f, item));
                        }
                        else if (ot == "Clothing" && IsKeptClothingSlot(t, slot))
                        {
                            cap.Add(new KeyValuePair<FieldInfo, object>(f, item));
                        }
                    }
                }
                if (cap.Count > 0)
                {
                    Captured[id] = cap;
                    Plugin.Log.LogInfo("MaterialEditor: captured " + cap.Count + " entries before load.");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("MaterialEditor capture: " + e.Message); }
        }

        private static void ExtSaveAfter(object __instance)
        {
            try
            {
                if (Tickets.Count == 0 || __instance == null) return;
                ChaControl ctrl = Resolve(__instance);
                if (ctrl == null) return;
                int id = ctrl.GetInstanceID();
                Ticket ticket;
                if (!Tickets.TryGetValue(id, out ticket)) return;
                if (Time.realtimeSinceStartup > ticket.ExpireAt)
                {
                    Tickets.Remove(id);
                    Captured.Remove(id);
                    return;
                }

                List<KeyValuePair<FieldInfo, object>> cap;
                Captured.TryGetValue(id, out cap);

                int curCoord = -1;
                try
                {
                    PropertyInfo cip = __instance.GetType().GetProperty("CurrentCoordinateIndex",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (cip != null) curCoord = ToInt(cip.GetValue(__instance, null), -1);
                }
                catch { }

                int restored = 0;
                int remappedCount = 0;
                Type ctype = __instance.GetType();
                for (int li = 0; li < Lists.Length; li++)
                {
                    FieldInfo f = ctype.GetField(Lists[li], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f == null) continue;
                    IList list = f.GetValue(__instance) as IList;
                    if (list == null) continue;

                    // 0) 先剥离新卡中未被勾选采纳的源饰品槽位，防止与重映射目标槽号撞槽
                    if (ticket.TakenSrcAccSlots != null)
                    {
                        for (int j = list.Count - 1; j >= 0; j--)
                        {
                            object item = list[j];
                            if (Convert.ToString(GetField(item, "ObjectType")) != "Accessory") continue;
                            int coord = ToInt(GetField(item, "CoordinateIndex"), -3);
                            if (curCoord >= 0 && coord != curCoord) continue;
                            int srcSlot = ToInt(GetField(item, "Slot"), -3);
                            if (!ticket.TakenSrcAccSlots.Contains(srcSlot))
                                list.RemoveAt(j);
                        }
                    }

                    // 1) 为顺位后移的新卡饰品重映射 Slot 槽号
                    if (ticket.RemappedAccSlots != null && ticket.RemappedAccSlots.Count > 0)
                    {
                        for (int j = 0; j < list.Count; j++)
                        {
                            object item = list[j];
                            if (Convert.ToString(GetField(item, "ObjectType")) != "Accessory") continue;
                            int coord = ToInt(GetField(item, "CoordinateIndex"), -3);
                            if (curCoord >= 0 && coord != curCoord) continue;
                            int oldSlot = ToInt(GetField(item, "Slot"), -3);
                            int newSlot;
                            if (ticket.RemappedAccSlots.TryGetValue(oldSlot, out newSlot))
                            {
                                SetField(item, "Slot", newSlot);
                                remappedCount++;
                            }
                        }
                    }

                    // 2) 删掉新卡写入到锁定/保留槽的冲突条目，再整体回插原快照
                    for (int j = list.Count - 1; j >= 0; j--)
                    {
                        if (RemoveAfterLoad(list[j], f, cap, ticket, curCoord)) list.RemoveAt(j);
                    }
                    if (cap != null)
                    {
                        for (int i = 0; i < cap.Count; i++)
                        {
                            if (cap[i].Key != f) continue;
                            list.Add(cap[i].Value);
                            restored++;
                        }
                    }
                }
                if (restored > 0 || remappedCount > 0)
                    Plugin.Log.LogInfo("MaterialEditor: restored=" + restored + " remapped=" + remappedCount + " (coord=" + curCoord + ").");
            }
            catch (Exception e) { Plugin.Log.LogWarning("MaterialEditor restore: " + e.Message); }
        }

        private static bool RemoveAfterLoad(
            object item,
            FieldInfo f,
            List<KeyValuePair<FieldInfo, object>> cap,
            Ticket ticket,
            int curCoord)
        {
            string ot = Convert.ToString(GetField(item, "ObjectType"));
            int slot = ToInt(GetField(item, "Slot"), -3);
            int coord = ToInt(GetField(item, "CoordinateIndex"), -3);
            if (ticket != null && (curCoord < 0 || coord == curCoord))
            {
                // P0 #7 修复：补全 || ticket.AllAccessories 与逐部位服装判断
                if (ot == "Accessory" && (ticket.AllAccessories || ticket.Slots.Contains(slot))) return true;
                if (ot == "Clothing" && IsKeptClothingSlot(ticket, slot)) return true;
            }
            if (cap != null)
            {
                for (int i = 0; i < cap.Count; i++)
                {
                    if (cap[i].Key != f) continue;
                    object c = cap[i].Value;
                    if (Convert.ToString(GetField(c, "ObjectType")) != ot) continue;
                    if (ToInt(GetField(c, "Slot"), -2) != slot) continue;
                    if (ToInt(GetField(c, "CoordinateIndex"), -2) != coord) continue;
                    return true;
                }
            }
            return false;
        }
    }
}
