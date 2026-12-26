using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ExtensibleSaveFormat;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// 统一处理胸部数值（Pushup + BreastPhysicsController）与骨骼数值（KKABMX）的精确按部位合并：
    /// - v4.3.1 根治 PushupController.OnCardBeingSaved 触发的 1 帧 RecalculateBodyCoroutine 竞态覆写旧胸问题；
    /// - v4.3.1 仅换身体+胸且保留原衣服时，自动把旧衣 Pushup 高级模式(UseAdvanced)的基础胸围同步为新胸型，防旧衣压扁新胸；
    /// - 精确分离脸骨/身体骨/饰品骨并始终写出 v2 LZ4 格式。
    /// </summary>
    internal static class AbmxAndBustMerger
    {
        internal const string PushupId = "com.deathweasel.bepinex.pushup";
        internal const string BreastPhysicsId = "com.snw.bepinex.breastphysicscontroller";
        internal const string AbmxId = "KKABMPlugin.ABMData";
        internal const string BonerStateSyncId = "BonerStateSync";

        private static readonly string[] AbmFaceHints =
        {
            "face", "head", "eye", "eyelash", "eyebrow", "mouth", "chin", "cheek",
            "nose", "ear", "jaw", "tongue", "teeth", "hitomi", "mayu", "kuti", "hana", "mimi", "ago", "hoo"
        };

        private static readonly string[] AbmHairHints =
        {
            "hair", "ct_hair", "cf_j_hair", "a_n_hair"
        };

        // 服装/裙摆/服饰骨骼关键词：从身体骨骼中精确剥离到“服装骨骼”（v4.3.2）
        private static readonly string[] AbmClothesHints =
        {
            "cf_d_sk_", "cf_j_sk_", "cf_d_skirt", "cf_j_skirt", "cf_s_sk_",
            "ct_clothes", "c_t_skirt", "skirt", "ribbon", "necktie", "bowtie",
            "sleeve", "cape", "mantle", "collar", "apron", "frill", "scarf",
            "panty", "bra_", "top_", "bot_", "shoe", "heel", "glove", "sock"
        };

        // ------------------------------------------------------------ Pushup 协程竞态防护

        /// <summary>
        /// 关键修复（v4.3.1 胸部被旧卡覆写根因）：
        /// PushupController.OnCardBeingSaved 末尾会调用 RecalculateBody(true, coroutine: true) 排队一个 1 帧后执行的协程；
        /// 在内部保存 beforePath / 撤销快照后必须立刻停止该协程，防止 1 帧后把旧角色的小胸 BaseData 写回盖掉新角色！
        /// </summary>
        internal static void CancelPendingPushupCoroutines(ChaControl ctrl)
        {
            if (ctrl == null) return;
            try
            {
                Component[] comps = ctrl.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c == null) continue;
                    if (c.GetType().Name != "PushupController") continue;
                    MonoBehaviour mb = c as MonoBehaviour;
                    if (mb != null) mb.StopAllCoroutines();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("CancelPendingPushupCoroutines: " + e.Message);
            }
        }

        // ------------------------------------------------------------ 胸部 / Pushup / BreastPhysics

        /// <summary>
        /// 人物卡合并 Pushup & BreastPhysics：
        /// - Pushup_BodyData 绑定 CBody（勾选身体即采用新卡基础胸型；若新卡无 Pushup 则不沿用旧 BodyData）
        /// - Pushup_BraData / Pushup_TopData 绑定 CCoordSet
        /// - 当 takeBody && !takeCoordSet（换新胸、留旧衣）时，自动把旧衣的 ClothData 基础维度同步到新胸型并关掉 UseAdvanced，
        ///   保留旧衣的 EnablePushup / Firmness / Lift / Squeeze 开关，彻底防止旧衣高级模式缓存把新胸压扁！
        /// - BreastPhysicsController 绑定 CBody
        /// </summary>
        internal static void MergeCharacterBustAndPushup(
            ChaFileControl before,
            ChaFileControl src,
            bool takeBody,
            bool takeCoordSet)
        {
            try
            {
                if (takeBody)
                {
                    ExtendedSave.SetExtendedDataById(before, BreastPhysicsId,
                        ExtendedSave.GetExtendedDataById(src, BreastPhysicsId));
                }

                PluginData bPush = ExtendedSave.GetExtendedDataById(before, PushupId);
                PluginData sPush = ExtendedSave.GetExtendedDataById(src, PushupId);
                if (bPush == null && sPush == null) return;

                if (takeBody && takeCoordSet)
                {
                    ExtendedSave.SetExtendedDataById(before, PushupId, sPush);
                    return;
                }
                if (!takeBody && !takeCoordSet)
                {
                    ExtendedSave.SetExtendedDataById(before, PushupId, bPush);
                    return;
                }

                PluginData merged = new PluginData();
                merged.version = sPush != null ? sPush.version : (bPush != null ? bPush.version : 0);
                merged.data = new Dictionary<string, object>();

                CopyPushupKey(merged, takeBody ? sPush : bPush, "Pushup_BodyData");

                if (takeBody && !takeCoordSet)
                {
                    // 换新胸、留旧衣：把旧衣 Bra/Top 字典的基础胸围同步到新身体并关闭 UseAdvanced，防旧衣压扁新胸
                    object newBaseBody = BuildPushupBodyData(sPush, src);
                    if (!CopyAndSyncClothPushup(merged, bPush, "Pushup_BraData", newBaseBody))
                        CopyPushupKey(merged, bPush, "Pushup_BraData");
                    if (!CopyAndSyncClothPushup(merged, bPush, "Pushup_TopData", newBaseBody))
                        CopyPushupKey(merged, bPush, "Pushup_TopData");
                }
                else
                {
                    // !takeBody && takeCoordSet（留旧胸、换新衣）：同样把新衣的 UseAdvanced 同步到旧身体，防新衣把旧胸拉变形
                    object oldBaseBody = BuildPushupBodyData(bPush, before);
                    if (!CopyAndSyncClothPushup(merged, sPush, "Pushup_BraData", oldBaseBody))
                        CopyPushupKey(merged, sPush, "Pushup_BraData");
                    if (!CopyAndSyncClothPushup(merged, sPush, "Pushup_TopData", oldBaseBody))
                        CopyPushupKey(merged, sPush, "Pushup_TopData");
                }

                if (merged.data.Count == 0)
                    ExtendedSave.SetExtendedDataById(before, PushupId, null);
                else
                    ExtendedSave.SetExtendedDataById(before, PushupId, merged);

                Plugin.Log.LogInfo("Pushup merged (chara): takeBody=" + takeBody + " takeCoord=" + takeCoordSet
                    + " keys=" + merged.data.Count);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Pushup chara merge failed: " + e.Message);
            }
        }

        private static Type FindPushupType(string shortName)
        {
            Assembly asm = ReflectionUtil.FindAssembly(GameCompat.PushupAssemblyName);
            if (asm == null) return null;
            try
            {
                Type[] types = asm.GetTypes();
                for (int i = 0; i < types.Length; i++)
                    if (types[i].Name == shortName) return types[i];
            }
            catch { }
            return null;
        }

        private static object BuildPushupBodyData(PluginData pushData, ChaFileControl card)
        {
            try
            {
                Type bodyType = FindPushupType("BodyData");
                if (bodyType == null) return null;

                if (pushData != null && pushData.data != null)
                {
                    object raw;
                    if (pushData.data.TryGetValue("Pushup_BodyData", out raw))
                    {
                        byte[] bytes = raw as byte[];
                        if (bytes != null && bytes.Length > 0)
                        {
                            Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                            MethodInfo deser = serializer != null
                                ? ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[])) : null;
                            if (deser != null)
                                return deser.MakeGenericMethod(bodyType).Invoke(null, new object[] { bytes });
                        }
                    }
                }

                if (card != null && card.custom != null && card.custom.body != null)
                {
                    ConstructorInfo ctor = bodyType.GetConstructor(new Type[] { typeof(ChaFileBody) });
                    if (ctor != null) return ctor.Invoke(new object[] { card.custom.body });
                }
            }
            catch { }
            return null;
        }

        private static bool CopyAndSyncClothPushup(PluginData dst, PluginData srcPush, string key, object targetBodyData)
        {
            if (dst == null || srcPush == null || srcPush.data == null) return false;
            object raw;
            if (!srcPush.data.TryGetValue(key, out raw) || raw == null) return false;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0 || targetBodyData == null) return false;

            try
            {
                Type clothType = FindPushupType("ClothData");
                Type bodyType = targetBodyData.GetType();
                Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                if (clothType == null || serializer == null) return false;

                MethodInfo deser = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
                MethodInfo ser = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
                if (deser == null || ser == null) return false;

                Type dictType = typeof(Dictionary<,>).MakeGenericType(typeof(int), clothType);
                IDictionary dict = deser.MakeGenericMethod(dictType).Invoke(null, new object[] { bytes }) as IDictionary;
                if (dict == null) return false;

                MethodInfo copyTo = bodyType.GetMethod("CopyTo", BindingFlags.Instance | BindingFlags.Public);
                PropertyInfo useAdvProp = clothType.GetProperty("UseAdvanced", BindingFlags.Instance | BindingFlags.Public);
                if (copyTo == null || useAdvProp == null) return false;

                foreach (DictionaryEntry kv in dict)
                {
                    object cloth = kv.Value;
                    if (cloth == null) continue;
                    copyTo.Invoke(targetBodyData, new object[] { cloth });
                    useAdvProp.SetValue(cloth, false, null);
                }

                byte[] packed = ser.MakeGenericMethod(dictType).Invoke(null, new object[] { dict }) as byte[];
                if (packed != null)
                {
                    dst.data[key] = packed;
                    return true;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Pushup cloth sync (" + key + "): " + e.Message);
            }
            return false;
        }

        /// <summary>
        /// 服装卡合并坐标级 Pushup（PushupCoordinate_TopData 绑定上衣 kind 0，PushupCoordinate_BraData 绑定内衣 kind 2）。
        /// </summary>
        internal static void MergeCoordinatePushup(
            ChaFileCoordinate current,
            PluginData beforeCoordPushup,
            bool keepAllClothes,
            bool[] loadKinds)
        {
            try
            {
                if (current == null) return;
                bool keepTop = keepAllClothes || (loadKinds != null && loadKinds.Length > 0 && !loadKinds[0]);
                bool keepBra = keepAllClothes || (loadKinds != null && loadKinds.Length > 2 && !loadKinds[2]);
                if (!keepTop && !keepBra) return; // 全部用新卡的坐标 Pushup

                PluginData cardPush = ExtendedSave.GetExtendedDataById(current, PushupId);
                if (keepTop && keepBra)
                {
                    ExtendedSave.SetExtendedDataById(current, PushupId, beforeCoordPushup);
                    return;
                }

                PluginData merged = new PluginData();
                merged.version = cardPush != null ? cardPush.version : (beforeCoordPushup != null ? beforeCoordPushup.version : 1);
                merged.data = new Dictionary<string, object>();

                CopyPushupKey(merged, keepTop ? beforeCoordPushup : cardPush, "PushupCoordinate_TopData");
                CopyPushupKey(merged, keepBra ? beforeCoordPushup : cardPush, "PushupCoordinate_BraData");

                if (merged.data.Count == 0)
                    ExtendedSave.SetExtendedDataById(current, PushupId, null);
                else
                    ExtendedSave.SetExtendedDataById(current, PushupId, merged);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Pushup coord merge failed: " + e.Message);
            }
        }

        private static void CopyPushupKey(PluginData dst, PluginData src, string key)
        {
            if (dst == null || src == null || src.data == null) return;
            object val;
            if (src.data.TryGetValue(key, out val) && val != null)
                dst.data[key] = val;
        }

        // ------------------------------------------------------------ 骨骼数值（KKABMX）

        /// <summary>
        /// Studio 与 Maker 共用的人物卡 KKABMX 四类骨骼精确合并（v4.3.2）：
        /// - 0 = 脸部骨骼 (takeFace)
        /// - 1 = 身体骨骼 (takeBody，纯净体型/胸/四肢骨骼，不含 cf_d_sk* 等服装裙摆骨)
        /// - 2 = 服装/饰品骨骼 (takeClothes：cf_d_sk* / cf_j_sk* / skirt 等服装骨 + BoneLocation >= 10 饰品/坐标骨)
        /// - 3 = 头发骨骼 (takeHair：cf_j_hair* / ct_hair* 等，跟随基础头发或头发饰品)
        /// </summary>
        internal static void MergeCharacterAbm(
            ChaControl ctrl,
            ChaFileControl before,
            ChaFileControl src,
            bool takeFace,
            bool takeBody,
            bool takeClothes,
            bool takeHair)
        {
            if (!takeFace && !takeBody && !takeClothes && !takeHair)
            {
                ExtendedSave.SetExtendedDataById(before, AbmxId,
                    ExtendedSave.GetExtendedDataById(before, AbmxId));
                return;
            }

            if (takeFace && takeBody && takeClothes && takeHair)
            {
                ExtendedSave.SetExtendedDataById(before, AbmxId,
                    ExtendedSave.GetExtendedDataById(src, AbmxId));
                return;
            }

            try
            {
                PluginData beforeData = ExtendedSave.GetExtendedDataById(before, AbmxId);
                PluginData cardData = ExtendedSave.GetExtendedDataById(src, AbmxId);
                if (beforeData == null && cardData == null) return;

                HashSet<string> headBones = CollectHeadBonesExcludingHair(ctrl);
                List<object> beforeBones = ReadAbmBones(beforeData);
                List<object> cardBones = ReadAbmBones(cardData);
                List<object> mergedBones = new List<object>(beforeBones.Count + cardBones.Count);
                HashSet<string> addedNames = new HashSet<string>(StringComparer.Ordinal);

                // 先收集新卡里被勾选的骨骼，避免同名骨骼重复叠加
                for (int i = 0; i < cardBones.Count; i++)
                {
                    int kind = AbmBoneKind(cardBones[i], headBones);
                    bool take = (kind == 0 && takeFace) || (kind == 1 && takeBody)
                        || (kind == 2 && takeClothes) || (kind == 3 && takeHair);
                    if (!take) continue;
                    string bname = GetBoneName(cardBones[i]);
                    if (!string.IsNullOrEmpty(bname)) addedNames.Add(bname);
                    mergedBones.Add(cardBones[i]);
                }

                // 再保留旧卡里未被勾选覆盖的骨骼
                for (int i = 0; i < beforeBones.Count; i++)
                {
                    int kind = AbmBoneKind(beforeBones[i], headBones);
                    bool replaced = (kind == 0 && takeFace) || (kind == 1 && takeBody)
                        || (kind == 2 && takeClothes) || (kind == 3 && takeHair);
                    if (replaced) continue;
                    string bname = GetBoneName(beforeBones[i]);
                    if (!string.IsNullOrEmpty(bname) && addedNames.Contains(bname)) continue;
                    mergedBones.Add(beforeBones[i]);
                }

                if (mergedBones.Count == 0)
                {
                    ExtendedSave.SetExtendedDataById(before, AbmxId, null);
                    return;
                }

                PluginData merged = new PluginData();
                merged.version = 2;
                merged.data = new Dictionary<string, object>();
                merged.data["boneData"] = WriteAbmBones(mergedBones);
                ExtendedSave.SetExtendedDataById(before, AbmxId, merged);

                Plugin.Log.LogInfo("ABM merged: face=" + takeFace + " body=" + takeBody
                    + " clothes=" + takeClothes + " hair=" + takeHair
                    + " total=" + mergedBones.Count + " (before=" + beforeBones.Count + ", card=" + cardBones.Count + ")");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("ABM merge failed, fallback by body flag: " + e.Message);
                if (takeBody || takeFace)
                    ExtendedSave.SetExtendedDataById(before, AbmxId, ExtendedSave.GetExtendedDataById(src, AbmxId));
            }
        }

        private static HashSet<string> CollectHeadBonesExcludingHair(ChaControl ctrl)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            HashSet<Transform> hairRoots = new HashSet<Transform>();
            try
            {
                if (ctrl != null && ctrl.objHair != null)
                {
                    for (int h = 0; h < ctrl.objHair.Length; h++)
                        if (ctrl.objHair[h] != null) hairRoots.Add(ctrl.objHair[h].transform);
                }
                GameObject head = ctrl != null ? ctrl.objHeadBone : null;
                if (head == null) return set;
                set.Add(head.name);
                Transform[] all = head.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform tr = all[i];
                    if (tr == null) continue;
                    if (IsUnderAny(tr, hairRoots)) continue;
                    if (LooksLikeHairBone(tr.name)) continue;
                    set.Add(tr.name);
                }
            }
            catch { }
            return set;
        }

        private static bool IsUnderAny(Transform tr, HashSet<Transform> roots)
        {
            if (roots == null || roots.Count == 0) return false;
            Transform cur = tr;
            while (cur != null)
            {
                if (roots.Contains(cur)) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool LooksLikeHairBone(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            for (int i = 0; i < AbmHairHints.Length; i++)
                if (lower.IndexOf(AbmHairHints[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static bool LooksLikeClothesBone(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            for (int i = 0; i < AbmClothesHints.Length; i++)
                if (lower.IndexOf(AbmClothesHints[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static string GetBoneName(object modifier)
        {
            if (modifier == null) return null;
            try
            {
                PropertyInfo pn = modifier.GetType().GetProperty("BoneName", BindingFlags.Instance | BindingFlags.Public);
                return pn != null ? pn.GetValue(modifier, null) as string : null;
            }
            catch { return null; }
        }

        /// <summary>0=脸骨 1=身体骨 2=服装/裙摆/饰品骨 3=头发骨。</summary>
        private static int AbmBoneKind(object modifier, HashSet<string> headBones)
        {
            string name = null;
            int location = 0;
            try
            {
                Type t = modifier.GetType();
                PropertyInfo pn = t.GetProperty("BoneName", BindingFlags.Instance | BindingFlags.Public);
                if (pn != null) name = pn.GetValue(modifier, null) as string;
                PropertyInfo pl = t.GetProperty("BoneLocation", BindingFlags.Instance | BindingFlags.Public);
                if (pl != null) location = Convert.ToInt32(pl.GetValue(modifier, null));
            }
            catch { }
            if (location >= 10) return 2;
            if (string.IsNullOrEmpty(name)) return 1;
            if (LooksLikeHairBone(name)) return 3;
            if (LooksLikeClothesBone(name)) return 2;
            if (headBones != null && headBones.Contains(name)) return 0;
            string lower = name.ToLowerInvariant();
            for (int i = 0; i < AbmFaceHints.Length; i++)
                if (lower.IndexOf(AbmFaceHints[i], StringComparison.Ordinal) >= 0) return 0;
            return 1;
        }

        private static List<object> ReadAbmBones(PluginData data)
        {
            List<object> result = new List<object>();
            if (data == null || data.data == null) return result;
            if (TryInvokeAbmxReader("ReadModifiers", data, result)) return result;

            object raw;
            if (!data.data.TryGetValue("boneData", out raw)) return result;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return result;

            Type boneType = ReflectionUtil.FindLoadedType("KKABMX.Core.BoneModifier");
            Type serializer = ReflectionUtil.FindLoadedType("MessagePack.LZ4MessagePackSerializer");
            if (boneType == null || serializer == null) throw new InvalidOperationException("KKABMX/MessagePack 未加载");
            MethodInfo deserialize = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
            if (deserialize == null) throw new InvalidOperationException("LZ4MessagePackSerializer.Deserialize 未找到");

            Type listType = typeof(List<>).MakeGenericType(boneType);
            object list = deserialize.MakeGenericMethod(listType).Invoke(null, new object[] { bytes });
            IEnumerable items = list as IEnumerable;
            if (items == null) return result;
            foreach (object item in items) if (item != null) result.Add(item);
            return result;
        }

        private static List<object> ReadAbmCoordBones(PluginData data)
        {
            List<object> result = new List<object>();
            if (data == null || data.data == null) return result;
            // 服装卡 ABMData 同时存在 v2 (Dictionary<string, BoneModifierData>) 与 v3 (List<BoneModifier>)，
            // 优先复用 KKABMX/KKSABMX 原生 ReadCoordModifiers，彻底消除跨版本反序列化异常。
            if (TryInvokeAbmxReader("ReadCoordModifiers", data, result)) return result;
            return ReadAbmBones(data);
        }

        private static bool TryInvokeAbmxReader(string methodName, PluginData data, List<object> target)
        {
            try
            {
                Type ctrlType = ReflectionUtil.FindLoadedType("KKABMX.Core.BoneController");
                if (ctrlType == null) return false;
                MethodInfo m = ctrlType.GetMethod(methodName,
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new Type[] { typeof(PluginData) }, null);
                if (m == null) return false;
                IEnumerable items = m.Invoke(null, new object[] { data }) as IEnumerable;
                if (items == null) return true;
                foreach (object item in items) if (item != null) target.Add(item);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static byte[] WriteAbmBones(List<object> bones)
        {
            Type boneType = ReflectionUtil.FindLoadedType("KKABMX.Core.BoneModifier");
            Type serializer = ReflectionUtil.FindLoadedType("MessagePack.LZ4MessagePackSerializer");
            if (boneType == null || serializer == null) throw new InvalidOperationException("KKABMX/MessagePack 未加载");
            MethodInfo serialize = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
            if (serialize == null) throw new InvalidOperationException("LZ4MessagePackSerializer.Serialize 未找到");

            Type listType = typeof(List<>).MakeGenericType(boneType);
            object list = Activator.CreateInstance(listType);
            MethodInfo add = listType.GetMethod("Add", new Type[] { boneType });
            for (int i = 0; i < bones.Count; i++) add.Invoke(list, new object[] { bones[i] });
            return (byte[])serialize.MakeGenericMethod(listType).Invoke(null, new object[] { list });
        }

        // ------------------------------------------------------------ 服装卡实时套装级骨骼快照与分通道合并（ABMX + BonerStateSync）

        internal sealed class SavedAbmxEntry
        {
            public string BoneName;
            public object BoneLocation;
            public bool WasCoordSpecific;
            public object ClonedData;
            public int Kind; // 0=脸 1=身体 2=服装/饰品 3=头发
        }

        internal sealed class CoordBoneSnapshot
        {
            public int CoordIndex;
            public readonly List<SavedAbmxEntry> AbmxBefore = new List<SavedAbmxEntry>();
            public readonly List<object> BonerBefore = new List<object>();
            public bool HasLiveAbmx;
            public bool HasLiveBoner;
        }

        private static bool IsClothesOrAccessoryBone(string boneName, int boneLocation)
        {
            if (boneLocation >= 10) return true;
            if (string.IsNullOrEmpty(boneName)) return false;
            return LooksLikeClothesBone(boneName);
        }

        private static bool ShouldTakeCoordBone(string boneName, int boneLocation, bool takeBodyBone, bool takeClothesBone)
        {
            if (IsClothesOrAccessoryBone(boneName, boneLocation))
                return takeClothesBone;
            if (LooksLikeHairBone(boneName))
                return takeClothesBone;
            return takeBodyBone;
        }

        private static Component FindComponentByTypeName(ChaControl ctrl, string fullTypeName)
        {
            if (ctrl == null) return null;
            Type t = ReflectionUtil.FindLoadedType(fullTypeName);
            if (t == null) return null;
            return ctrl.GetComponent(t);
        }

        /// <summary>
        /// 服装卡读取前：直接从实时内存的 KKABMX.BoneController 与 ABMXStateSync.OutfitSyncController
        /// 捕获当前套装的真实骨骼状态，彻底根治 ctrl.nowCoordinate ExtendedData 为 null 导致原角色套装级身体骨骼被清零的问题。
        /// </summary>
        internal static CoordBoneSnapshot CaptureLiveCoordinateBones(ChaControl ctrl)
        {
            CoordBoneSnapshot snap = new CoordBoneSnapshot();
            if (ctrl == null) return snap;
            int coordIdx = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;
            snap.CoordIndex = coordIdx;
            ChaFileDefine.CoordinateType coordType = (ChaFileDefine.CoordinateType)coordIdx;

            // 1) 实时 KKABMX BoneController 快照
            try
            {
                Component boneCtrl = FindComponentByTypeName(ctrl, "KKABMX.Core.BoneController");
                if (boneCtrl != null)
                {
                    MethodInfo getAll = boneCtrl.GetType().GetMethod("GetAllModifiers", Type.EmptyTypes);
                    IEnumerable mods = getAll != null ? getAll.Invoke(boneCtrl, null) as IEnumerable : null;
                    if (mods != null)
                    {
                        snap.HasLiveAbmx = true;
                        HashSet<string> headBones = CollectHeadBonesExcludingHair(ctrl);
                        foreach (object mod in mods)
                        {
                            if (mod == null) continue;
                            Type mt = mod.GetType();
                            PropertyInfo pName = mt.GetProperty("BoneName", BindingFlags.Instance | BindingFlags.Public);
                            PropertyInfo pLoc = mt.GetProperty("BoneLocation", BindingFlags.Instance | BindingFlags.Public);
                            MethodInfo mIsCoord = mt.GetMethod("IsCoordinateSpecific", Type.EmptyTypes);
                            MethodInfo mGetMod = mt.GetMethod("GetModifier", new Type[] { typeof(ChaFileDefine.CoordinateType) });
                            if (pName == null || mGetMod == null) continue;

                            string bName = pName.GetValue(mod, null) as string;
                            object bLoc = pLoc != null ? pLoc.GetValue(mod, null) : null;
                            bool isCoordSpec = mIsCoord != null && Convert.ToBoolean(mIsCoord.Invoke(mod, null));
                            object modData = mGetMod.Invoke(mod, new object[] { coordType });
                            if (modData == null) continue;

                            MethodInfo mClone = modData.GetType().GetMethod("Clone", Type.EmptyTypes);
                            object cloned = mClone != null ? mClone.Invoke(modData, null) : null;
                            if (cloned == null) continue;

                            SavedAbmxEntry entry = new SavedAbmxEntry();
                            entry.BoneName = bName;
                            entry.BoneLocation = bLoc;
                            entry.WasCoordSpecific = isCoordSpec;
                            entry.ClonedData = cloned;
                            entry.Kind = AbmBoneKind(mod, headBones);
                            snap.AbmxBefore.Add(entry);
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CaptureLiveCoordinateBones ABMX: " + e.Message); }

            // 2) 实时 ABMXStateSync OutfitSyncController 快照
            try
            {
                Component syncCtrl = FindComponentByTypeName(ctrl, "ABMXStateSync.OutfitSyncController");
                if (syncCtrl != null)
                {
                    PropertyInfo pLookup = syncCtrl.GetType().GetProperty("RuleLookup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    IDictionary lookup = pLookup != null ? pLookup.GetValue(syncCtrl, null) as IDictionary : null;
                    if (lookup != null)
                    {
                        snap.HasLiveBoner = true;
                        foreach (DictionaryEntry kv in lookup)
                        {
                            object rule = kv.Value;
                            if (rule == null) continue;
                            PropertyInfo pCoord = rule.GetType().GetProperty("Coordinate", BindingFlags.Instance | BindingFlags.Public);
                            int rc = pCoord != null ? Convert.ToInt32(pCoord.GetValue(rule, null)) : -99;
                            if (rc != coordIdx) continue;
                            MethodInfo mClone = rule.GetType().GetMethod("Clone", Type.EmptyTypes);
                            object cloned = mClone != null ? mClone.Invoke(rule, null) : rule;
                            if (cloned != null) snap.BonerBefore.Add(cloned);
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CaptureLiveCoordinateBones BonerStateSync: " + e.Message); }

            return snap;
        }

        /// <summary>
        /// 服装卡读取后、ReloadControllersForCoordinate 之前：
        /// 按「身体骨骼 / 服装骨骼」双开关过滤 current 上的 KKABMPlugin.ABMData 与 BonerStateSync 扩展数据，
        /// 并将原角色保留的 BonerStateSync 规则合并回 current，确保 OutfitSyncController 重载时精准生效。
        /// </summary>
        internal static void FilterCoordinateExtBones(
            ChaFileCoordinate current,
            CoordBoneSnapshot snap,
            bool takeBodyBone,
            bool takeClothesBone)
        {
            if (current == null || (takeBodyBone && takeClothesBone)) return;

            // 1) 过滤服装卡上的 KKABMPlugin.ABMData（仅保留已勾选类别的新卡骨骼；原角色骨骼随后由 ApplyPreservedLiveCoordinateBones 精准恢复）
            try
            {
                PluginData cardAbmx = ExtendedSave.GetExtendedDataById(current, AbmxId);
                if (!takeBodyBone && !takeClothesBone)
                {
                    ExtendedSave.SetExtendedDataById(current, AbmxId, null);
                }
                else if (cardAbmx != null)
                {
                    List<object> cardBones = ReadAbmCoordBones(cardAbmx);
                    List<object> kept = new List<object>(cardBones.Count);
                    for (int i = 0; i < cardBones.Count; i++)
                    {
                        object bm = cardBones[i];
                        string bn = GetBoneName(bm);
                        int loc = 0;
                        try
                        {
                            PropertyInfo pl = bm.GetType().GetProperty("BoneLocation", BindingFlags.Instance | BindingFlags.Public);
                            if (pl != null) loc = Convert.ToInt32(pl.GetValue(bm, null));
                        }
                        catch { }
                        if (ShouldTakeCoordBone(bn, loc, takeBodyBone, takeClothesBone))
                            kept.Add(bm);
                    }
                    if (kept.Count == 0)
                    {
                        ExtendedSave.SetExtendedDataById(current, AbmxId, null);
                    }
                    else
                    {
                        PluginData filtered = new PluginData();
                        filtered.version = 3;
                        filtered.data = new Dictionary<string, object>();
                        filtered.data["boneData"] = WriteAbmBones(kept);
                        ExtendedSave.SetExtendedDataById(current, AbmxId, filtered);
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("FilterCoordinateExtBones ABMX: " + e.Message); }

            // 2) 过滤并合并 BonerStateSync（ABMXStateSync）规则：支持身体骨骼（含脚掌/脚趾）与服装骨骼独立控制
            try
            {
                Type ruleType = ReflectionUtil.FindLoadedType("ABMXStateSync.BoneStateRule");
                Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                if (ruleType == null || serializer == null) return;
                MethodInfo deser = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
                MethodInfo ser = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
                if (deser == null || ser == null) return;

                Type listType = typeof(List<>).MakeGenericType(ruleType);
                IList mergedList = Activator.CreateInstance(listType) as IList;
                if (mergedList == null) return;

                PropertyInfo pRuleName = ruleType.GetProperty("Name", BindingFlags.Instance | BindingFlags.Public);
                PropertyInfo pRuleCoord = ruleType.GetProperty("Coordinate", BindingFlags.Instance | BindingFlags.Public);

                // 先保留原角色未勾选类别的规则（Coordinate 设为 -1 供服装卡读取器写回当前套装）
                if (snap != null && snap.BonerBefore.Count > 0)
                {
                    for (int i = 0; i < snap.BonerBefore.Count; i++)
                    {
                        object r = snap.BonerBefore[i];
                        if (r == null) continue;
                        string rn = pRuleName != null ? pRuleName.GetValue(r, null) as string : null;
                        if (ShouldTakeCoordBone(rn, 0, takeBodyBone, takeClothesBone)) continue;
                        MethodInfo mClone = r.GetType().GetMethod("Clone", Type.EmptyTypes);
                        object rc = mClone != null ? mClone.Invoke(r, null) : r;
                        if (rc != null)
                        {
                            if (pRuleCoord != null) pRuleCoord.SetValue(rc, -1, null);
                            mergedList.Add(rc);
                        }
                    }
                }

                // 再合入新卡已勾选类别的规则
                PluginData cardBoner = ExtendedSave.GetExtendedDataById(current, BonerStateSyncId);
                if (cardBoner != null && cardBoner.data != null)
                {
                    object raw;
                    if (cardBoner.data.TryGetValue("BonerPropertyList", out raw))
                    {
                        byte[] bytes = raw as byte[];
                        if (bytes != null && bytes.Length > 0)
                        {
                            IList srcRules = deser.MakeGenericMethod(listType).Invoke(null, new object[] { bytes }) as IList;
                            if (srcRules != null)
                            {
                                for (int i = 0; i < srcRules.Count; i++)
                                {
                                    object r = srcRules[i];
                                    if (r == null) continue;
                                    string rn = pRuleName != null ? pRuleName.GetValue(r, null) as string : null;
                                    if (!ShouldTakeCoordBone(rn, 0, takeBodyBone, takeClothesBone)) continue;
                                    mergedList.Add(r);
                                }
                            }
                        }
                    }
                }

                if (mergedList.Count == 0)
                {
                    ExtendedSave.SetExtendedDataById(current, BonerStateSyncId, null);
                }
                else
                {
                    byte[] packed = ser.MakeGenericMethod(listType).Invoke(null, new object[] { mergedList }) as byte[];
                    if (packed != null)
                    {
                        PluginData pd = new PluginData();
                        pd.version = cardBoner != null ? cardBoner.version : 1;
                        pd.data = new Dictionary<string, object>();
                        pd.data["BonerPropertyList"] = packed;
                        ExtendedSave.SetExtendedDataById(current, BonerStateSyncId, pd);
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("FilterCoordinateExtBones BonerStateSync: " + e.Message); }
        }

        /// <summary>
        /// v0.11.2 轻量服装卡撤销专用：完整还原快照中的实时 KKABMX 骨骼与 Per-Coord 状态（含清理撤销前新卡新增的修改器）。
        /// </summary>
        internal static void RestoreAllLiveCoordinateBones(ChaControl ctrl, CoordBoneSnapshot snap)
        {
            ApplyPreservedLiveCoordinateBones(ctrl, snap, false, false);
        }

        /// <summary>
        /// ReloadControllersForCoordinate 之后：
        /// 将原角色在快照中保留类别的实时 KKABMX 套装级骨骼精准恢复回 BoneController（修复 ShinomiyaKaguya 大腿/腰部骨骼被清零），
        /// 并清除任何由新卡写入但未勾选类别的残留修改器。
        /// </summary>
        internal static void ApplyPreservedLiveCoordinateBones(
            ChaControl ctrl,
            CoordBoneSnapshot snap,
            bool takeBodyBone,
            bool takeClothesBone)
        {
            if (ctrl == null || snap == null || (takeBodyBone && takeClothesBone)) return;
            try
            {
                Component boneCtrl = FindComponentByTypeName(ctrl, "KKABMX.Core.BoneController");
                if (boneCtrl == null) return;

                Type ctrlType = boneCtrl.GetType();
                ChaFileDefine.CoordinateType coordType = (ChaFileDefine.CoordinateType)snap.CoordIndex;
                int coordCount = (ctrl.chaFile != null && ctrl.chaFile.coordinate != null) ? ctrl.chaFile.coordinate.Length : GameCompat.DefaultCoordCount;

                MethodInfo getAll = ctrlType.GetMethod("GetAllModifiers", Type.EmptyTypes);
                MethodInfo getOrAdd = null;
                MethodInfo[] ms = ctrlType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i].Name == "GetOrAddModifier" && ms[i].GetParameters().Length == 2)
                    {
                        getOrAdd = ms[i];
                        break;
                    }
                }
                MethodInfo removeMod = ctrlType.GetMethod("RemoveModifier", BindingFlags.Instance | BindingFlags.Public);
                MethodInfo mOnDataChangedCo = ctrlType.GetMethod("OnDataChangedCo", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo mApplyEffects = ctrlType.GetMethod("ApplyEffects", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                PropertyInfo pNeedsBase = ctrlType.GetProperty("NeedsBaselineUpdate", BindingFlags.Instance | BindingFlags.Public);

                // 索引原快照里所有需要保留的骨骼
                Dictionary<string, SavedAbmxEntry> preserved = new Dictionary<string, SavedAbmxEntry>(StringComparer.Ordinal);
                for (int i = 0; i < snap.AbmxBefore.Count; i++)
                {
                    SavedAbmxEntry e = snap.AbmxBefore[i];
                    if (e == null || string.IsNullOrEmpty(e.BoneName)) continue;
                    int locInt = e.BoneLocation != null ? Convert.ToInt32(e.BoneLocation) : 0;
                    if (!ShouldTakeCoordBone(e.BoneName, locInt, takeBodyBone, takeClothesBone))
                        preserved[e.BoneName] = e;
                }

                // 1) 清理任何当前存在、属于未勾选类别且不在原快照中的新卡残留修改器
                bool removedAny = false;
                if (getAll != null)
                {
                    IEnumerable mods = getAll.Invoke(boneCtrl, null) as IEnumerable;
                    List<object> toClean = new List<object>();
                    if (mods != null)
                    {
                        foreach (object m in mods) if (m != null) toClean.Add(m);
                    }
                    for (int i = 0; i < toClean.Count; i++)
                    {
                        object mod = toClean[i];
                        Type mt = mod.GetType();
                        string bName = GetBoneName(mod);
                        if (string.IsNullOrEmpty(bName)) continue;
                        PropertyInfo pLoc = mt.GetProperty("BoneLocation", BindingFlags.Instance | BindingFlags.Public);
                        int locInt = pLoc != null ? Convert.ToInt32(pLoc.GetValue(mod, null)) : 0;
                        if (ShouldTakeCoordBone(bName, locInt, takeBodyBone, takeClothesBone)) continue;
                        if (preserved.ContainsKey(bName)) continue;

                        MethodInfo mGetMod = mt.GetMethod("GetModifier", new Type[] { typeof(ChaFileDefine.CoordinateType) });
                        object curData = mGetMod != null ? mGetMod.Invoke(mod, new object[] { coordType }) : null;
                        if (curData != null)
                        {
                            MethodInfo mClear = curData.GetType().GetMethod("Clear", Type.EmptyTypes);
                            if (mClear != null) mClear.Invoke(curData, null);
                        }
                        MethodInfo mIsEmpty = mt.GetMethod("IsEmpty", Type.EmptyTypes);
                        if (mIsEmpty != null && Convert.ToBoolean(mIsEmpty.Invoke(mod, null)))
                        {
                            MethodInfo mReset = mt.GetMethod("Reset", Type.EmptyTypes);
                            if (mReset != null) mReset.Invoke(mod, null);
                            if (removeMod != null) removeMod.Invoke(boneCtrl, new object[] { mod });
                            removedAny = true;
                        }
                    }
                }

                // 2) 恢复原角色快照中属于未勾选类别的骨骼数值（含 Per-Coord 与非 Per-Coord 状态）
                int restoredCount = 0;
                if (getOrAdd != null)
                {
                    foreach (KeyValuePair<string, SavedAbmxEntry> kv in preserved)
                    {
                        SavedAbmxEntry e = kv.Value;
                        if (e.ClonedData == null || e.BoneLocation == null) continue;
                        object mod = getOrAdd.Invoke(boneCtrl, new object[] { e.BoneName, e.BoneLocation });
                        if (mod == null) continue;
                        Type mt = mod.GetType();
                        MethodInfo mIsCoord = mt.GetMethod("IsCoordinateSpecific", Type.EmptyTypes);
                        bool nowCoordSpec = mIsCoord != null && Convert.ToBoolean(mIsCoord.Invoke(mod, null));
                        if (e.WasCoordSpecific && !nowCoordSpec)
                        {
                            MethodInfo mMakeCoord = mt.GetMethod("MakeCoordinateSpecific", new Type[] { typeof(int) });
                            if (mMakeCoord != null) mMakeCoord.Invoke(mod, new object[] { coordCount });
                        }
                        MethodInfo mGetMod = mt.GetMethod("GetModifier", new Type[] { typeof(ChaFileDefine.CoordinateType) });
                        object dstData = mGetMod != null ? mGetMod.Invoke(mod, new object[] { coordType }) : null;
                        if (dstData != null)
                        {
                            MethodInfo mCopyTo = e.ClonedData.GetType().GetMethod("CopyTo", new Type[] { dstData.GetType() });
                            if (mCopyTo != null)
                            {
                                mCopyTo.Invoke(e.ClonedData, new object[] { dstData });
                                restoredCount++;
                            }
                        }
                        if (!e.WasCoordSpecific && nowCoordSpec)
                        {
                            MethodInfo mMakeNon = mt.GetMethod("MakeNonCoordinateSpecific", new Type[] { typeof(ChaFileDefine.CoordinateType) });
                            if (mMakeNon != null) mMakeNon.Invoke(mod, new object[] { coordType });
                        }
                    }
                }

                // 严禁设置 NeedsFullRefresh = true：BoneController.LateUpdate() 遇 NeedsFullRefresh 会调 OnReload(Studio, false)，
                // 从人物卡 chaFile.extendedData 全量覆盖 ModifierDict，直接抹掉刚刚载入的新服装卡套装级骨骼（如 cf_d_sk_00_00 / cf_d_sk_top）！
                // 正确做法：先同步 ApplyEffects() 将新裙与保留身体骨立即应用到活体骨骼（早于 ctrl.Reload），
                // 再重启 OnDataChangedCo() 在帧末绑定新模型骨骼并更新备份/基线。
                if (mApplyEffects != null)
                {
                    try { mApplyEffects.Invoke(boneCtrl, null); } catch { }
                }
                MonoBehaviour boneMb = boneCtrl as MonoBehaviour;
                if (boneMb != null && mOnDataChangedCo != null)
                {
                    try
                    {
                        boneMb.StopAllCoroutines();
                        IEnumerator co = mOnDataChangedCo.Invoke(boneCtrl, null) as IEnumerator;
                        if (co != null) boneMb.StartCoroutine(co);
                    }
                    catch { }
                }
                if (removedAny && pNeedsBase != null) pNeedsBase.SetValue(boneCtrl, true, null);

                // 若当前已无残留规则或规则变更，先同步刷新 ManagedBones 再重新触发一次 OutfitSyncController 评估
                Component syncCtrl = FindComponentByTypeName(ctrl, "ABMXStateSync.OutfitSyncController");
                if (syncCtrl != null)
                {
                    MethodInfo mRebuild = syncCtrl.GetType().GetMethod("RebuildManagedBones", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mRebuild != null) mRebuild.Invoke(syncCtrl, null);
                    MethodInfo mDefer = syncCtrl.GetType().GetMethod("DeferOutfitEvaluation", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mDefer != null)
                        mDefer.Invoke(syncCtrl, new object[] { "PartialLoad" });
                }

                if (restoredCount > 0 || removedAny)
                    Plugin.Log.LogInfo("Coord bones preserved: restored=" + restoredCount + " cleaned=" + removedAny
                        + " (bodyBone=" + takeBodyBone + " clothBone=" + takeClothesBone + ")");
            }
            catch (Exception e) { Plugin.Log.LogWarning("ApplyPreservedLiveCoordinateBones: " + e.Message); }
        }

        /// <summary>人物卡按「身体骨骼 / 服装骨骼」精确合并 BonerStateSync（ABMXStateSync）规则。</summary>
        internal static void MergeCharacterBonerStateSync(
            ChaFileControl before,
            ChaFileControl src,
            bool takeBodyBone,
            bool takeClothesBone)
        {
            if (before == null || src == null) return;
            try
            {
                PluginData bData = ExtendedSave.GetExtendedDataById(before, BonerStateSyncId);
                PluginData sData = ExtendedSave.GetExtendedDataById(src, BonerStateSyncId);
                if (bData == null && sData == null) return;
                if (takeBodyBone && takeClothesBone)
                {
                    ExtendedSave.SetExtendedDataById(before, BonerStateSyncId, sData);
                    return;
                }
                if (!takeBodyBone && !takeClothesBone)
                {
                    ExtendedSave.SetExtendedDataById(before, BonerStateSyncId, bData);
                    return;
                }

                Type ruleType = ReflectionUtil.FindLoadedType("ABMXStateSync.BoneStateRule");
                Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                if (ruleType == null || serializer == null) return;
                MethodInfo deser = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
                MethodInfo ser = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
                if (deser == null || ser == null) return;

                Type listType = typeof(List<>).MakeGenericType(ruleType);
                IList merged = Activator.CreateInstance(listType) as IList;
                if (merged == null) return;
                PropertyInfo pName = ruleType.GetProperty("Name", BindingFlags.Instance | BindingFlags.Public);

                if (bData != null && bData.data != null && bData.data.ContainsKey("BonerPropertyList"))
                {
                    byte[] bytes = bData.data["BonerPropertyList"] as byte[];
                    if (bytes != null && bytes.Length > 0)
                    {
                        IList list = deser.MakeGenericMethod(listType).Invoke(null, new object[] { bytes }) as IList;
                        if (list != null)
                        {
                            for (int i = 0; i < list.Count; i++)
                            {
                                string rn = pName != null ? pName.GetValue(list[i], null) as string : null;
                                if (!ShouldTakeCoordBone(rn, 0, takeBodyBone, takeClothesBone))
                                    merged.Add(list[i]);
                            }
                        }
                    }
                }
                if (sData != null && sData.data != null && sData.data.ContainsKey("BonerPropertyList"))
                {
                    byte[] bytes = sData.data["BonerPropertyList"] as byte[];
                    if (bytes != null && bytes.Length > 0)
                    {
                        IList list = deser.MakeGenericMethod(listType).Invoke(null, new object[] { bytes }) as IList;
                        if (list != null)
                        {
                            for (int i = 0; i < list.Count; i++)
                            {
                                string rn = pName != null ? pName.GetValue(list[i], null) as string : null;
                                if (ShouldTakeCoordBone(rn, 0, takeBodyBone, takeClothesBone))
                                    merged.Add(list[i]);
                            }
                        }
                    }
                }

                if (merged.Count == 0)
                {
                    ExtendedSave.SetExtendedDataById(before, BonerStateSyncId, null);
                    return;
                }
                byte[] packed = ser.MakeGenericMethod(listType).Invoke(null, new object[] { merged }) as byte[];
                if (packed != null)
                {
                    PluginData outPd = new PluginData();
                    outPd.version = sData != null ? sData.version : bData.version;
                    outPd.data = new Dictionary<string, object>();
                    outPd.data["BonerPropertyList"] = packed;
                    ExtendedSave.SetExtendedDataById(before, BonerStateSyncId, outPd);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("MergeCharacterBonerStateSync: " + e.Message); }
        }
    }
}
