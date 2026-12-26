using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ExtensibleSaveFormat;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// 人物卡按 17 项细分勾选精确合并第三方插件扩展数据（v4.3.2）：
    /// - KSOX（皮肤/眼部贴图）：按 KoiSkinOverlayX.TexType 拆分为 脸部贴图 / 身体贴图 / 眼睛贴图 三通道（带 _TextureID_ 冲突重映射）
    /// - UncensorSelector（跟随 CBody）
    /// - HairAccessoryCustomizer（跟随 CHairAcc）
    /// - MaterialEditor：
    ///     * Character(4) 按 MaterialName/RendererName 拆为 脸皮材质 / 眼睛材质 / 身体材质 三通道
    ///     * Hair(3) 跟随 CHair
    ///     * Clothing(1) 跟随 CClothes
    ///     * Accessory(2) 按 CharacterAccMergePlan 精确分离 服装饰品 / 头发饰品 并同步顺位重映射槽号！
    /// </summary>
    internal static class ExtDataMerger
    {
        internal const string KsoxId = "KSOX";
        internal const string UncensorId = "com.deathweasel.bepinex.uncensorselector";
        internal const string HairAccId = "com.deathweasel.bepinex.hairaccessorycustomizer";
        internal const string MaterialEditorId = "com.deathweasel.bepinex.materialeditor";

        private static string[] MeListKeys { get { return GameCompat.MeListKeys; } }

        // 眼睛材质优先匹配（涵盖中/日/英眼部关键词，避免 cf_m_face眼白 / eyeline / o_eyebase 被 face 关键词误吞）
        private static readonly string[] EyeMatHints =
        {
            "hitomi", "sirome", "eyeline", "eyelash", "matsuge", "eyebase",
            "cf_m_eye", "cm_m_eye", "iris", "sclera", "cornea", "o_eye",
            "眼白", "白目", "瞳", "睫", "眼线", "眼線", "黑目", "黒目", "眼球", "虹膜", "目白"
        };

        private static readonly string[] FaceMatHints =
        {
            "face", "head", "mayuge", "eyebrow", "brow", "noseline", "nose",
            "tooth", "teeth", "tang", "tongue", "mouth", "lip", "cheek",
            "ear", "kuti", "hana", "mimi", "namida", "tear"
        };

        private static readonly string[] BodyMatHints =
        {
            "body", "nail", "underhair", "pubic", "nip", "dan", "tama",
            "penis", "dick", "ball", "vag", "pussy", "uncensor", "torso",
            "arm", "leg", "hand", "foot", "skin"
        };

        // ------------------------------------------------------------ KSOX 三通道精准拆分（脸部 / 身体 / 眼睛贴图）

        /// <summary>
        /// 合并 KoiSkinOverlayX (KSOX) 贴图数据：
        /// TexType: BodyOver=1, BodyUnder=3 -> takeBodyOv;
        ///          FaceOver=2, FaceUnder=4, EyebrowUnder=20 -> takeFaceOv;
        ///          EyeUnder=5, EyeOver=6, EyeUnderL=7, EyeOverL=8, EyeUnderR=9, EyeOverR=10, EyelineUnder=30 -> takeEyeOv。
        /// </summary>
        internal static void MergeCharacterKsox(
            ChaFileControl before,
            ChaFileControl src,
            bool takeFaceOv,
            bool takeBodyOv,
            bool takeEyeOv,
            int targetCoordCount)
        {
            try
            {
                PluginData bData = ExtendedSave.GetExtendedDataById(before, KsoxId);
                PluginData sData = ExtendedSave.GetExtendedDataById(src, KsoxId);
                if (bData == null && sData == null) return;

                // 优先走 KSOX v2 (Lookup + _TextureID_<id>)：即便是全取/全留，当 MoreOutfits 套装数扩展时也要补齐 7..N 映射
                bool bIsV2 = bData != null && bData.data != null && bData.data.ContainsKey("Lookup");
                bool sIsV2 = sData != null && sData.data != null && sData.data.ContainsKey("Lookup");

                if (bIsV2 || sIsV2)
                {
                    MergeKsoxV2(before, bData, sData, takeFaceOv, takeBodyOv, takeEyeOv, targetCoordCount);
                }
                else
                {
                    if (takeFaceOv && takeBodyOv && takeEyeOv)
                    {
                        ExtendedSave.SetExtendedDataById(before, KsoxId, sData);
                        return;
                    }
                    if (!takeFaceOv && !takeBodyOv && !takeEyeOv)
                    {
                        ExtendedSave.SetExtendedDataById(before, KsoxId, bData);
                        return;
                    }
                    MergeKsoxLegacy(before, bData, sData, takeFaceOv, takeBodyOv, takeEyeOv);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("KSOX split merge failed, fallback: " + e.Message);
                if (takeBodyOv || takeFaceOv || takeEyeOv)
                    ExtendedSave.SetExtendedDataById(before, KsoxId, ExtendedSave.GetExtendedDataById(src, KsoxId));
            }
        }

        private static bool ShouldTakeKsoxTexType(int texType, bool takeFaceOv, bool takeBodyOv, bool takeEyeOv)
        {
            // KoiSkinOverlayX.TexType:
            // BodyOver=1, BodyUnder=3
            if (texType == 1 || texType == 3) return takeBodyOv;
            // FaceOver=2, FaceUnder=4, EyebrowUnder=20
            if (texType == 2 || texType == 4 || texType == 20) return takeFaceOv;
            // EyeUnder=5, EyeOver=6, EyeUnderL=7, EyeOverL=8, EyeUnderR=9, EyeOverR=10, EyelineUnder=30
            if ((texType >= 5 && texType <= 10) || texType == 30) return takeEyeOv;
            return takeBodyOv && takeFaceOv;
        }

        private static Dictionary<int, int> PickFallbackKsoxMap(Dictionary<int, Dictionary<int, int>> lookup)
        {
            if (lookup == null || lookup.Count == 0) return null;
            Dictionary<int, int> m;
            if (lookup.TryGetValue(0, out m) && m != null) return m;
            foreach (KeyValuePair<int, Dictionary<int, int>> kv in lookup)
                if (kv.Value != null) return kv.Value;
            return null;
        }

        private static void MergeKsoxV2(
            ChaFileControl before,
            PluginData bData,
            PluginData sData,
            bool takeFaceOv,
            bool takeBodyOv,
            bool takeEyeOv,
            int targetCoordCount)
        {
            Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
            if (serializer == null) return;
            MethodInfo deser = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
            MethodInfo ser = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
            if (deser == null || ser == null) return;

            Type lookupType = typeof(Dictionary<int, Dictionary<int, int>>);
            Dictionary<int, Dictionary<int, int>> bLookup = ReadKsoxLookup(bData, lookupType, deser);
            Dictionary<int, Dictionary<int, int>> sLookup = ReadKsoxLookup(sData, lookupType, deser);
            Dictionary<int, int> bFallback = PickFallbackKsoxMap(bLookup);
            Dictionary<int, int> sFallback = PickFallbackKsoxMap(sLookup);

            // 覆盖 0..targetCoordCount-1（含 MoreOutfits 额外套装 7..N），确保换脸/换体/换装在任意额外套装都完整生效！
            int count = Math.Max(7, targetCoordCount);
            HashSet<int> allCoords = new HashSet<int>();
            for (int c = 0; c < count; c++) allCoords.Add(c);

            Dictionary<int, Dictionary<int, int>> outLookup = new Dictionary<int, Dictionary<int, int>>();
            Dictionary<int, byte[]> outTextures = new Dictionary<int, byte[]>();
            Dictionary<int, int> srcTexIdRemap = new Dictionary<int, int>();

            int nextId = 1;
            if (bData != null && bData.data != null)
            {
                foreach (string k in bData.data.Keys)
                {
                    if (k != null && k.StartsWith("_TextureID_", StringComparison.Ordinal))
                    {
                        int parsed;
                        if (int.TryParse(k.Substring("_TextureID_".Length), out parsed) && parsed >= nextId)
                            nextId = parsed + 1;
                    }
                }
            }

            foreach (int coord in allCoords)
            {
                Dictionary<int, int> mergedMap = new Dictionary<int, int>();
                Dictionary<int, int> bMap = null;
                if (bLookup != null) bLookup.TryGetValue(coord, out bMap);
                if (bMap == null) bMap = bFallback;

                Dictionary<int, int> sMap = null;
                if (sLookup != null) sLookup.TryGetValue(coord, out sMap);
                if (sMap == null) sMap = sFallback;

                // 先保留 before 中未被覆盖的 TexType
                if (bMap != null)
                {
                    foreach (KeyValuePair<int, int> kv in bMap)
                    {
                        if (ShouldTakeKsoxTexType(kv.Key, takeFaceOv, takeBodyOv, takeEyeOv)) continue;
                        byte[] blob = GetKsoxTextureBlob(bData, kv.Value);
                        if (blob != null)
                        {
                            mergedMap[kv.Key] = kv.Value;
                            outTextures[kv.Value] = blob;
                        }
                    }
                }

                // 再合入 src 中被勾选的 TexType（自动防 _TextureID_ 撞号）
                if (sMap != null)
                {
                    foreach (KeyValuePair<int, int> kv in sMap)
                    {
                        if (!ShouldTakeKsoxTexType(kv.Key, takeFaceOv, takeBodyOv, takeEyeOv)) continue;
                        byte[] blob = GetKsoxTextureBlob(sData, kv.Value);
                        if (blob == null) continue;
                        int dstId;
                        if (!srcTexIdRemap.TryGetValue(kv.Value, out dstId))
                        {
                            if (!outTextures.ContainsKey(kv.Value)) dstId = kv.Value;
                            else
                            {
                                while (outTextures.ContainsKey(nextId)) nextId++;
                                dstId = nextId++;
                            }
                            srcTexIdRemap[kv.Value] = dstId;
                        }
                        mergedMap[kv.Key] = dstId;
                        outTextures[dstId] = blob;
                    }
                }

                if (mergedMap.Count > 0) outLookup[coord] = mergedMap;
            }

            if (outLookup.Count == 0 || outTextures.Count == 0)
            {
                ExtendedSave.SetExtendedDataById(before, KsoxId, null);
                return;
            }

            PluginData merged = new PluginData();
            merged.version = 2;
            merged.data = new Dictionary<string, object>();
            byte[] packedLookup = ser.MakeGenericMethod(lookupType).Invoke(null, new object[] { outLookup }) as byte[];
            if (packedLookup == null) return;
            merged.data["Lookup"] = packedLookup;
            foreach (KeyValuePair<int, byte[]> kv in outTextures)
                merged.data["_TextureID_" + kv.Key] = kv.Value;

            ExtendedSave.SetExtendedDataById(before, KsoxId, merged);
            Plugin.Log.LogInfo("KSOX v2 merged: face=" + takeFaceOv + " body=" + takeBodyOv
                + " eye=" + takeEyeOv + " texCount=" + outTextures.Count);
        }

        private static Dictionary<int, Dictionary<int, int>> ReadKsoxLookup(PluginData pd, Type lookupType, MethodInfo deser)
        {
            if (pd == null || pd.data == null) return null;
            object raw;
            if (!pd.data.TryGetValue("Lookup", out raw)) return null;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                return deser.MakeGenericMethod(lookupType).Invoke(null, new object[] { bytes }) as Dictionary<int, Dictionary<int, int>>;
            }
            catch { return null; }
        }

        private static byte[] GetKsoxTextureBlob(PluginData pd, int texId)
        {
            if (pd == null || pd.data == null) return null;
            object raw;
            if (pd.data.TryGetValue("_TextureID_" + texId, out raw))
                return raw as byte[];
            return null;
        }

        private static void MergeKsoxLegacy(
            ChaFileControl before,
            PluginData bData,
            PluginData sData,
            bool takeFaceOv,
            bool takeBodyOv,
            bool takeEyeOv)
        {
            PluginData merged = new PluginData();
            merged.version = sData != null ? sData.version : (bData != null ? bData.version : 1);
            merged.data = new Dictionary<string, object>();

            if (bData != null && bData.data != null)
            {
                foreach (KeyValuePair<string, object> kv in bData.data)
                    if (!ShouldTakeLegacyKsoxKey(kv.Key, takeFaceOv, takeBodyOv, takeEyeOv))
                        merged.data[kv.Key] = kv.Value;
            }
            if (sData != null && sData.data != null)
            {
                foreach (KeyValuePair<string, object> kv in sData.data)
                    if (ShouldTakeLegacyKsoxKey(kv.Key, takeFaceOv, takeBodyOv, takeEyeOv))
                        merged.data[kv.Key] = kv.Value;
            }

            if (merged.data.Count == 0) ExtendedSave.SetExtendedDataById(before, KsoxId, null);
            else ExtendedSave.SetExtendedDataById(before, KsoxId, merged);
        }

        private static bool ShouldTakeLegacyKsoxKey(string key, bool takeFaceOv, bool takeBodyOv, bool takeEyeOv)
        {
            if (string.IsNullOrEmpty(key)) return false;
            string low = key.ToLowerInvariant();
            if (low.IndexOf("eyebrow", StringComparison.Ordinal) >= 0) return takeFaceOv;
            if (low.IndexOf("eye", StringComparison.Ordinal) >= 0) return takeEyeOv;
            if (low.IndexOf("face", StringComparison.Ordinal) >= 0) return takeFaceOv;
            if (low.IndexOf("body", StringComparison.Ordinal) >= 0) return takeBodyOv;
            return takeBodyOv && takeFaceOv;
        }

        // ------------------------------------------------------------ 第三方扩展数据（Uncensor / HairAcc / MaterialEditor）

        internal static void MergeCharacterThirdPartyExtData(
            ChaControl ctrl,
            ChaFileControl before,
            ChaFileControl src,
            bool takeFace,
            bool takeBody,
            bool takeHair,
            bool takeClothes,
            bool takeClothesAcc,
            bool takeHairAcc,
            bool takeFaceMat,
            bool takeEyeMat,
            bool takeBodyMat,
            HashSet<int> locks,
            bool replaceMode,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            // 1) UncensorSelector：跟随身体
            if (takeBody)
            {
                try
                {
                    ExtendedSave.SetExtendedDataById(before, UncensorId,
                        ExtendedSave.GetExtendedDataById(src, UncensorId));
                }
                catch (Exception e) { Plugin.Log.LogWarning("UncensorSelector merge: " + e.Message); }
            }

            // 2) HairAccessoryCustomizer：跟随“头发饰品”(CHairAcc)，且未手动锁发饰时取新卡
            bool hasManualLocks = !replaceMode && locks != null && locks.Count > 0;
            if (takeHairAcc && !hasManualLocks)
            {
                try
                {
                    ExtendedSave.SetExtendedDataById(before, HairAccId,
                        ExtendedSave.GetExtendedDataById(src, HairAccId));
                }
                catch (Exception e) { Plugin.Log.LogWarning("HairAccessoryCustomizer merge: " + e.Message); }
            }

            // 3) MaterialEditor：按 脸皮 / 眼睛 / 身体 / 头发 / 服装本体 / 服装饰品 / 头发饰品 精确合并 + 槽号重映射 + 全头模安全脸皮材质迁移
            MergeCharacterMaterialEditor(
                ctrl, before, src, takeFace, takeFaceMat, takeEyeMat, takeBodyMat, takeHair,
                takeClothes, takeClothesAcc, takeHairAcc, locks, hasManualLocks, accPlan);
        }

        private static void MergeCharacterMaterialEditor(
            ChaControl ctrl,
            ChaFileControl before,
            ChaFileControl src,
            bool takeFace,
            bool takeFaceMat,
            bool takeEyeMat,
            bool takeBodyMat,
            bool takeHair,
            bool takeClothes,
            bool takeClothesAcc,
            bool takeHairAcc,
            HashSet<int> locks,
            bool hasManualLocks,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            try
            {
                PluginData bData = ExtendedSave.GetExtendedDataById(before, MaterialEditorId);
                PluginData sData = ExtendedSave.GetExtendedDataById(src, MaterialEditorId);
                if (bData == null && sData == null) return;

                // 仅在同时勾选基础脸型（takeFace）时才可走全量直拷；否则必须进入精细分支保护原头模 UV 绑定贴图！
                if (takeFace && takeFaceMat && takeEyeMat && takeBodyMat && takeHair
                    && takeClothes && takeClothesAcc && takeHairAcc && !hasManualLocks)
                {
                    ExtendedSave.SetExtendedDataById(before, MaterialEditorId, sData);
                    return;
                }
                if (!takeFaceMat && !takeEyeMat && !takeBodyMat && !takeHair
                    && !takeClothes && !takeClothesAcc && !takeHairAcc)
                {
                    ExtendedSave.SetExtendedDataById(before, MaterialEditorId, bData);
                    return;
                }

                Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                if (serializer == null) return;
                MethodInfo deserMethod = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
                MethodInfo serMethod = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
                if (deserMethod == null || serMethod == null) return;

                Type meCtrl = ReflectionUtil.FindLoadedType("KK_Plugins.MaterialEditor.MaterialEditorCharaController");
                if (meCtrl == null) return;

                PluginData merged = new PluginData();
                merged.version = sData != null ? sData.version : bData.version;
                merged.data = new Dictionary<string, object>();

                Dictionary<int, byte[]> mergedTex = new Dictionary<int, byte[]>();
                int texOffset = MergeTexDict(bData, mergedTex, deserMethod, 0);
                Dictionary<int, int> srcTexRemap = new Dictionary<int, int>();
                MergeTexDictWithRemap(sData, mergedTex, deserMethod, texOffset + 1, srcTexRemap);

                // 预先反序列化源卡各列表，便于识别源卡与目标角色之间的「原版头 <-> 自定义头模」双向脸皮材质映射
                FieldInfo[] meFields = new FieldInfo[MeListKeys.Length];
                IList[] bLists = new IList[MeListKeys.Length];
                IList[] sLists = new IList[MeListKeys.Length];
                for (int k = 0; k < MeListKeys.Length; k++)
                {
                    meFields[k] = meCtrl.GetField(MeListKeys[k], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (meFields[k] == null) continue;
                    Type lt = meFields[k].FieldType;
                    bLists[k] = DeserializeMeList(bData, MeListKeys[k], lt, deserMethod);
                    sLists[k] = DeserializeMeList(sData, MeListKeys[k], lt, deserMethod);
                }

                // 全头模安全脸皮材质迁移准备（当 !takeFace && takeFaceMat 时启用）：
                // 无论原版头、自定义头模还是同名 cf_m_face_00 头模：
                // - 始终保留目标角色自己的脸部 UV 绑定贴图与头模附属材质（防头模丢脸）
                // - 只转移源卡主脸皮的着色器/参数/颜色/关键字及 UV 无关质感贴图（MatCap/Ramp/NormalMapDetail/平铺微孔法线）
                // - 只写入目标角色实际存在的脸皮材质名（绝不残留源头模垃圾条目）
                bool safeFaceShaderOnly = !takeFace && takeFaceMat;
                string srcPrimaryFaceMat = null;
                List<string> targetFaceMats = null;
                HashSet<string> targetFaceMatSet = null;
                if (safeFaceShaderOnly)
                {
                    targetFaceMats = DetectLiveFaceSkinMaterials(ctrl);
                    if (targetFaceMats.Count == 0) targetFaceMats.Add("cf_m_face_00");
                    targetFaceMatSet = new HashSet<string>(targetFaceMats, StringComparer.Ordinal);
                    HashSet<string> srcFaceMats = CollectSrcFaceSkinMaterials(sLists);
                    srcPrimaryFaceMat = PickPrimaryFaceSkinMaterial(sLists, srcFaceMats);
                }

                // 同理检测身体材质名回退（如 cf_m_body <-> cm_m_body 或自定义体模）
                string srcPrimaryBodyMat = null;
                List<string> remapBodyTargets = null;
                if (takeBodyMat)
                {
                    List<string> targetBodyMats = DetectLiveBodySkinMaterials(ctrl);
                    HashSet<string> srcBodyMats = CollectSrcBodySkinMaterials(sLists);
                    srcPrimaryBodyMat = PickPrimaryBodySkinMaterial(sLists, srcBodyMats);
                    if (!string.IsNullOrEmpty(srcPrimaryBodyMat) && targetBodyMats.Count > 0)
                    {
                        bool anyDirectHit = false;
                        for (int ti = 0; ti < targetBodyMats.Count; ti++)
                        {
                            if (srcBodyMats.Contains(targetBodyMats[ti])) { anyDirectHit = true; break; }
                        }
                        if (!anyDirectHit)
                        {
                            remapBodyTargets = targetBodyMats;
                        }
                    }
                }

                bool anyListMerged = false;
                int keptCount = 0, takenCount = 0, remappedMatCount = 0;
                for (int k = 0; k < MeListKeys.Length; k++)
                {
                    string key = MeListKeys[k];
                    FieldInfo field = meFields[k];
                    if (field == null) continue;
                    Type listType = field.FieldType;

                    IList bList = bLists[k];
                    IList sList = sLists[k];
                    if ((bList == null || bList.Count == 0) && (sList == null || sList.Count == 0)) continue;

                    IList outList = Activator.CreateInstance(listType) as IList;
                    if (outList == null) continue;

                    bool isShaderParamList = GameCompat.IsMeShaderParamList(key);

                    if (bList != null)
                    {
                        for (int i = 0; i < bList.Count; i++)
                        {
                            object item = bList[i];
                            bool keepBefore = ShouldKeepFromBefore(item, takeFaceMat, takeEyeMat, takeBodyMat, takeHair,
                                takeClothes, takeClothesAcc, takeHairAcc, locks, hasManualLocks, accPlan);

                            // 安全脸皮迁移模式下：保留原角色所有非目标纯脸皮项（眉毛/口腔/头模附属）以及目标纯脸皮上的 UV 绑定贴图与渲染器显隐
                            if (!keepBefore && safeFaceShaderOnly && item != null
                                && GetStringField(item, "ObjectType") == "Character"
                                && ClassifyCharacterMaterial(item) == 0)
                            {
                                string bMat = GetStringField(item, "MaterialName");
                                bool onTargetFaceSkin = targetFaceMatSet != null && targetFaceMatSet.Contains(bMat);
                                if (!onTargetFaceSkin || !isShaderParamList
                                    || (key == "MaterialTexturePropertyList" && IsUvBoundFaceTexture(item)))
                                {
                                    keepBefore = true;
                                }
                            }

                            if (keepBefore)
                            {
                                outList.Add(item);
                                keptCount++;
                            }
                        }

                        // MoreOutfits 扩容补克隆：当旧角色 7→11 且保留发饰时，把模板套的保留发饰材质同步克隆到新增套装 7..10
                        if (accPlan != null && accPlan.BeforeHairCloneSource.Count > 0)
                        {
                            foreach (KeyValuePair<int, int> kv in accPlan.BeforeHairCloneSource)
                            {
                                int dstCoord = kv.Key;
                                int tplCoord = kv.Value;
                                HashSet<int> dstKept;
                                if (!accPlan.BeforeKeptByCoord.TryGetValue(dstCoord, out dstKept) || dstKept == null || dstKept.Count == 0)
                                    continue;
                                for (int i = 0; i < bList.Count; i++)
                                {
                                    object item = bList[i];
                                    if (item == null || GetStringField(item, "ObjectType") != "Accessory") continue;
                                    if (GetIntField(item, "CoordinateIndex", -1) != tplCoord) continue;
                                    int slot = GetIntField(item, "Slot", -1);
                                    if (!dstKept.Contains(slot)) continue;
                                    object clone = ShallowCloneWithCoord(item, dstCoord);
                                    if (clone != null) outList.Add(clone);
                                }
                            }
                        }
                    }
                    if (sList != null)
                    {
                        for (int i = 0; i < sList.Count; i++)
                        {
                            object item = sList[i];
                            if (!ShouldTakeFromSrc(item, takeFaceMat, takeEyeMat, takeBodyMat, takeHair,
                                takeClothes, takeClothesAcc, takeHairAcc, locks, hasManualLocks, accPlan))
                            {
                                continue;
                            }

                            string ot = GetStringField(item, "ObjectType");
                            if (safeFaceShaderOnly && ot == "Character" && ClassifyCharacterMaterial(item) == 0)
                            {
                                // 仅转移源卡主脸皮的 UV 无关着色器/参数/质感贴图，并直接映射到目标角色实际脸皮材质名
                                if (!isShaderParamList || string.IsNullOrEmpty(srcPrimaryFaceMat) || targetFaceMats == null)
                                    continue;
                                string mn = GetStringField(item, "MaterialName");
                                if (!string.Equals(mn, srcPrimaryFaceMat, StringComparison.Ordinal))
                                    continue;
                                if (key == "MaterialTexturePropertyList" && IsUvBoundFaceTexture(item))
                                    continue;

                                RemapTexIdIfNeeded(item, srcTexRemap);
                                for (int ti = 0; ti < targetFaceMats.Count; ti++)
                                {
                                    string dstMat = targetFaceMats[ti];
                                    if (string.Equals(dstMat, mn, StringComparison.Ordinal))
                                    {
                                        outList.Add(item);
                                        takenCount++;
                                    }
                                    else
                                    {
                                        object clone = ShallowCloneWithMaterialName(item, dstMat);
                                        if (clone != null) { outList.Add(clone); remappedMatCount++; }
                                    }
                                }
                                continue;
                            }

                            RemapTexIdIfNeeded(item, srcTexRemap);
                            RemapAccessorySlotIfNeeded(item, accPlan);
                            outList.Add(item);
                            takenCount++;

                            // 身体材质名跨体模回退映射（跳过 MainTex 防 UV 错位）
                            if (isShaderParamList && ot == "Character" && remapBodyTargets != null)
                            {
                                string mn = GetStringField(item, "MaterialName");
                                bool isMainTex = (key == "MaterialTexturePropertyList")
                                    && string.Equals(GetStringField(item, "Property"), "MainTex", StringComparison.OrdinalIgnoreCase);
                                if (!isMainTex && string.Equals(mn, srcPrimaryBodyMat, StringComparison.Ordinal))
                                {
                                    for (int ti = 0; ti < remapBodyTargets.Count; ti++)
                                    {
                                        object clone = ShallowCloneWithMaterialName(item, remapBodyTargets[ti]);
                                        if (clone != null) { outList.Add(clone); remappedMatCount++; }
                                    }
                                }
                            }
                        }

                        // MoreOutfits 跨套装发饰传播：当旧角色 11 套、新卡 7 套且点「仅换发」时，把新卡模板套的发饰材质克隆到额外套装 7..10
                        if (accPlan != null && accPlan.SrcHairCloneSource.Count > 0)
                        {
                            foreach (KeyValuePair<int, int> kv in accPlan.SrcHairCloneSource)
                            {
                                int dstCoord = kv.Key;
                                int tplCoord = kv.Value;
                                HashSet<int> dstTaken;
                                if (!accPlan.SrcTakenByCoord.TryGetValue(dstCoord, out dstTaken) || dstTaken == null || dstTaken.Count == 0)
                                    continue;
                                for (int i = 0; i < sList.Count; i++)
                                {
                                    object item = sList[i];
                                    if (item == null || GetStringField(item, "ObjectType") != "Accessory") continue;
                                    if (GetIntField(item, "CoordinateIndex", -1) != tplCoord) continue;
                                    int slot = GetIntField(item, "Slot", -1);
                                    if (!dstTaken.Contains(slot)) continue;
                                    object clone = ShallowCloneWithCoord(item, dstCoord);
                                    if (clone != null)
                                    {
                                        RemapTexIdIfNeeded(clone, srcTexRemap);
                                        RemapAccessorySlotIfNeeded(clone, accPlan);
                                        outList.Add(clone);
                                    }
                                }
                            }
                        }
                    }

                    if (outList.Count > 0)
                    {
                        byte[] packed = serMethod.MakeGenericMethod(listType).Invoke(null, new object[] { outList }) as byte[];
                        if (packed != null)
                        {
                            merged.data[key] = packed;
                            anyListMerged = true;
                        }
                    }
                }

                if (mergedTex.Count > 0 && anyListMerged)
                {
                    byte[] texPacked = serMethod.MakeGenericMethod(typeof(Dictionary<int, byte[]>))
                        .Invoke(null, new object[] { mergedTex }) as byte[];
                    if (texPacked != null) merged.data["TextureDictionary"] = texPacked;
                }

                if (anyListMerged)
                {
                    ExtendedSave.SetExtendedDataById(before, MaterialEditorId, merged);
                    Plugin.Log.LogInfo("MaterialEditor merged: faceMat=" + takeFaceMat + " eyeMat=" + takeEyeMat
                        + " bodyMat=" + takeBodyMat + " hair=" + takeHair
                        + " cloth=" + takeClothes + " cAcc=" + takeClothesAcc + " hAcc=" + takeHairAcc
                        + " kept=" + keptCount + " taken=" + takenCount + " remappedMat=" + remappedMatCount
                        + " tex=" + mergedTex.Count
                        + (safeFaceShaderOnly && targetFaceMats != null ? (" safeFaceMap:" + srcPrimaryFaceMat + "->" + string.Join(",", targetFaceMats.ToArray())) : ""));
                }
                else
                {
                    ExtendedSave.SetExtendedDataById(before, MaterialEditorId, null);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("MaterialEditor chara extData merge skipped: " + e.Message);
            }
        }

        /// <summary>
        /// 判断脸部 MaterialTextureProperty 是否为 UV 绑定贴图（MainTex / DetailMask / LineMask / ColorMask / AlphaMask / 1x1 烘焙法线等）。
        /// MatCap、Ramp、NormalMapDetail 以及高倍平铺微孔法线（如 Scale 30x50）属于 UV 无关质感贴图，可跨头模安全迁移。
        /// </summary>
        private static bool IsUvBoundFaceTexture(object item)
        {
            if (item == null) return true;
            string prop = GetStringField(item, "Property");
            if (string.IsNullOrEmpty(prop)) return true;
            string low = prop.ToLowerInvariant().TrimStart('_');

            // 明确属于 UV 无关的着色器质感/环境反射贴图
            if (low.IndexOf("matcap", StringComparison.Ordinal) >= 0
                || low.IndexOf("reflection", StringComparison.Ordinal) >= 0
                || low.IndexOf("ramp", StringComparison.Ordinal) >= 0
                || low == "normalmapdetail"
                || low == "detailnormalmap")
            {
                return false;
            }

            // 法线贴图：仅当显式高倍平铺（微孔细节法线，如 Scale >= 2）时才视为 UV 无关；1x1 烘焙头模法线按 UV 绑定拦截
            if (low == "normalmap" || low == "bumpmap")
            {
                try
                {
                    FieldInfo sf = item.GetType().GetField("Scale", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    object sv = sf != null ? sf.GetValue(item) : null;
                    if (sv is Vector2)
                    {
                        Vector2 v = (Vector2)sv;
                        if (Mathf.Abs(v.x) >= 2.0f || Mathf.Abs(v.y) >= 2.0f) return false;
                    }
                }
                catch { }
                return true;
            }

            // 其余（MainTex / DetailMask / LineMask / ColorMask / AlphaMask / EmissionMask / OcclusionMap / overtex* 等）均视为 UV 绑定贴图
            return true;
        }

        private static string CleanUnityMatName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw;
            int inst = s.IndexOf(" (Instance)", StringComparison.Ordinal);
            if (inst >= 0) s = s.Substring(0, inst);
            return s.Trim();
        }

        private static bool IsSkinShaderName(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return false;
            string low = shaderName.ToLowerInvariant();
            if (low.IndexOf("alpha", StringComparison.Ordinal) >= 0) return false;
            if (low.IndexOf("eye", StringComparison.Ordinal) >= 0) return false;
            return low.IndexOf("skin", StringComparison.Ordinal) >= 0
                || low.IndexOf("kkuts", StringComparison.Ordinal) >= 0;
        }

        private static bool IsNonSkinOverlayShaderName(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return false;
            string low = shaderName.ToLowerInvariant();
            return low.IndexOf("alpha", StringComparison.Ordinal) >= 0
                || low.IndexOf("eye", StringComparison.Ordinal) >= 0
                || low.IndexOf("mayuge", StringComparison.Ordinal) >= 0
                || low.IndexOf("noseline", StringComparison.Ordinal) >= 0
                || low.IndexOf("shadow", StringComparison.Ordinal) >= 0;
        }

        private static bool IsPureFaceSkinMatName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string low = name.ToLowerInvariant();
            if (low == "cf_m_face_00" || low == "cm_m_face_00" || low == "face") return true;
            // 排除 MaterialEditor 复制层 (_Copy)、以及中/日/英眼睛、睫毛、眉毛、口腔、牙齿、舌头、鼻线、泪滴等非纯脸皮材质
            string[] exclude = {
                "copy",
                "eye", "hitomi", "sirome", "mayu", "brow", "lash", "matsuge", "nose", "tang",
                "tongue", "tooth", "teeth", "mouth", "namida", "tear", "cloth", "star", "hair",
                "shadow", "alpha", "gag", "kuti", "acc", "blush", "hoho", "lip",
                "眼", "瞳", "睫", "眉", "牙", "齿", "齒", "舌", "口", "唇", "泪", "淚", "鼻",
                "影", "线", "線", "光", "腮", "白目", "黒目", "歯", "まゆ", "まつげ", "くち"
            };
            for (int i = 0; i < exclude.Length; i++)
                if (low.IndexOf(exclude[i], StringComparison.Ordinal) >= 0) return false;
            return low.IndexOf("face", StringComparison.Ordinal) >= 0 || low.IndexOf("head", StringComparison.Ordinal) >= 0;
        }

        private static bool IsPureBodySkinMatName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string low = name.ToLowerInvariant();
            if (low == "cf_m_body" || low == "cm_m_body" || low == "cf_m_body_00") return true;
            string[] exclude = {
                "copy", "alpha", "transparent", "liquid", "siru", "juice",
                "nail", "underhair", "pubic", "dan", "tama", "penis", "ball", "shadow", "silhouette",
                "gomu", "mnpa", "mnpb", "cloth",
                "指甲", "爪", "阴毛", "陰毛", "衣", "服", "裙", "袜", "鞋", "影", "饰", "飾", "汗", "水"
            };
            for (int i = 0; i < exclude.Length; i++)
                if (low.IndexOf(exclude[i], StringComparison.Ordinal) >= 0) return false;
            return low.IndexOf("body", StringComparison.Ordinal) >= 0;
        }

        private static List<string> DetectLiveFaceSkinMaterials(ChaControl ctrl)
        {
            List<string> skinShaderMats = new List<string>();
            List<string> fallbackMats = new List<string>();
            if (ctrl == null || ctrl.objHead == null) return skinShaderMats;
            try
            {
                Renderer[] rends = ctrl.objHead.GetComponentsInChildren<Renderer>(true);
                HashSet<string> seenSkin = new HashSet<string>(StringComparer.Ordinal);
                HashSet<string> seenFallback = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < rends.Length; i++)
                {
                    Renderer r = rends[i];
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) continue;
                        string mn = CleanUnityMatName(mats[m].name);
                        if (!IsPureFaceSkinMatName(mn)) continue;
                        string sh = mats[m].shader != null ? mats[m].shader.name : "";
                        if (IsSkinShaderName(sh))
                        {
                            if (seenSkin.Add(mn)) skinShaderMats.Add(mn);
                        }
                        else if (!IsNonSkinOverlayShaderName(sh))
                        {
                            if (seenFallback.Add(mn)) fallbackMats.Add(mn);
                        }
                    }
                }
            }
            catch { }
            return skinShaderMats.Count > 0 ? skinShaderMats : fallbackMats;
        }

        private static List<string> DetectLiveBodySkinMaterials(ChaControl ctrl)
        {
            List<string> skinShaderMats = new List<string>();
            List<string> fallbackMats = new List<string>();
            if (ctrl == null || ctrl.objBody == null) return skinShaderMats;
            try
            {
                Renderer[] rends = ctrl.objBody.GetComponentsInChildren<Renderer>(true);
                HashSet<string> seenSkin = new HashSet<string>(StringComparer.Ordinal);
                HashSet<string> seenFallback = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < rends.Length; i++)
                {
                    Renderer r = rends[i];
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) continue;
                        string mn = CleanUnityMatName(mats[m].name);
                        if (!IsPureBodySkinMatName(mn)) continue;
                        string sh = mats[m].shader != null ? mats[m].shader.name : "";
                        if (IsSkinShaderName(sh))
                        {
                            if (seenSkin.Add(mn)) skinShaderMats.Add(mn);
                        }
                        else if (!IsNonSkinOverlayShaderName(sh))
                        {
                            if (seenFallback.Add(mn)) fallbackMats.Add(mn);
                        }
                    }
                }
            }
            catch { }
            return skinShaderMats.Count > 0 ? skinShaderMats : fallbackMats;
        }

        private static HashSet<string> CollectSkinShaderMatNames(IList[] sLists, HashSet<string> candidates)
        {
            HashSet<string> skinMats = new HashSet<string>(StringComparer.Ordinal);
            if (sLists == null || candidates == null || candidates.Count == 0) return skinMats;
            // MaterialShaderList 在 MeListKeys 中位于索引 6
            for (int k = 0; k < sLists.Length; k++)
            {
                if (k >= MeListKeys.Length || MeListKeys[k] != "MaterialShaderList") continue;
                IList list = sLists[k];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    object item = list[i];
                    if (item == null || GetStringField(item, "ObjectType") != "Character") continue;
                    string mn = GetStringField(item, "MaterialName");
                    if (!candidates.Contains(mn)) continue;
                    string sh = GetStringField(item, "ShaderName");
                    string shOrig = GetStringField(item, "ShaderNameOriginal");
                    if (IsSkinShaderName(shOrig) || IsSkinShaderName(sh))
                        skinMats.Add(mn);
                }
            }
            return skinMats;
        }

        private static string PickPrimaryByShaderThenCount(IList[] sLists, HashSet<string> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            HashSet<string> preferred = CollectSkinShaderMatNames(sLists, candidates);
            HashSet<string> pool = preferred.Count > 0 ? preferred : candidates;
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int k = 0; k < sLists.Length; k++)
            {
                IList list = sLists[k];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    object item = list[i];
                    if (item == null || GetStringField(item, "ObjectType") != "Character") continue;
                    string mn = GetStringField(item, "MaterialName");
                    if (!pool.Contains(mn)) continue;
                    int c;
                    counts.TryGetValue(mn, out c);
                    counts[mn] = c + 1;
                }
            }
            string best = null;
            int bestCnt = -1;
            foreach (string cand in pool)
            {
                int c;
                counts.TryGetValue(cand, out c);
                if (c > bestCnt) { best = cand; bestCnt = c; }
            }
            return best;
        }

        private static HashSet<string> CollectSrcFaceSkinMaterials(IList[] sLists)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (sLists == null) return set;
            for (int k = 0; k < sLists.Length; k++)
            {
                IList list = sLists[k];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    object item = list[i];
                    if (item == null || GetStringField(item, "ObjectType") != "Character") continue;
                    string mn = GetStringField(item, "MaterialName");
                    if (IsPureFaceSkinMatName(mn)) set.Add(mn);
                }
            }
            return set;
        }

        private static string PickPrimaryFaceSkinMaterial(IList[] sLists, HashSet<string> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            if (candidates.Contains("cf_m_face_00")) return "cf_m_face_00";
            if (candidates.Contains("cm_m_face_00")) return "cm_m_face_00";
            if (candidates.Contains("Face")) return "Face";
            return PickPrimaryByShaderThenCount(sLists, candidates);
        }

        private static HashSet<string> CollectSrcBodySkinMaterials(IList[] sLists)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (sLists == null) return set;
            for (int k = 0; k < sLists.Length; k++)
            {
                IList list = sLists[k];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    object item = list[i];
                    if (item == null || GetStringField(item, "ObjectType") != "Character") continue;
                    string mn = GetStringField(item, "MaterialName");
                    if (IsPureBodySkinMatName(mn)) set.Add(mn);
                }
            }
            return set;
        }

        private static string PickPrimaryBodySkinMaterial(IList[] sLists, HashSet<string> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            if (candidates.Contains("cf_m_body")) return "cf_m_body";
            if (candidates.Contains("cm_m_body")) return "cm_m_body";
            if (candidates.Contains("cf_m_body_00")) return "cf_m_body_00";
            return PickPrimaryByShaderThenCount(sLists, candidates);
        }

        private static object ShallowCloneWithMaterialName(object item, string newMatName)
        {
            if (item == null || string.IsNullOrEmpty(newMatName)) return null;
            try
            {
                MethodInfo mc = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mc == null) return null;
                object clone = mc.Invoke(item, null);
                if (clone == null) return null;
                FieldInfo mf = clone.GetType().GetField("MaterialName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mf != null) mf.SetValue(clone, newMatName);
                return clone;
            }
            catch { return null; }
        }

        /// <summary>
        /// 手动移除饰品槽位时，捕获并清理当前角色内存中对应槽位的 MaterialEditor 与 HairAccessoryCustomizer 条目，
        /// 供轻量内存级单槽撤销零写盘还原。
        /// </summary>
        internal static int CaptureAndRemoveAccessoryExtData(
            ChaControl ctrl,
            HashSet<int> removedSlots,
            out List<KeyValuePair<FieldInfo, object>> capturedMe,
            out Dictionary<int, object> capturedHac)
        {
            capturedMe = new List<KeyValuePair<FieldInfo, object>>();
            capturedHac = new Dictionary<int, object>();
            if (ctrl == null || removedSlots == null || removedSlots.Count == 0) return 0;
            int removedEntries = 0;
            int curCoord = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;

            // 1) 捕获并清理 live MaterialEditorCharaController 中当前套装、目标槽位的饰品材质条目
            try
            {
                Type meCtrlType = ReflectionUtil.FindLoadedType("KK_Plugins.MaterialEditor.MaterialEditorCharaController");
                if (meCtrlType != null)
                {
                    Component meComp = ctrl.GetComponent(meCtrlType);
                    if (meComp != null)
                    {
                        for (int k = 0; k < MeListKeys.Length; k++)
                        {
                            FieldInfo f = meCtrlType.GetField(MeListKeys[k], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (f == null) continue;
                            IList list = f.GetValue(meComp) as IList;
                            if (list == null) continue;
                            for (int i = list.Count - 1; i >= 0; i--)
                            {
                                object item = list[i];
                                if (item == null || GetStringField(item, "ObjectType") != "Accessory") continue;
                                if (GetIntField(item, "CoordinateIndex", -1) != curCoord) continue;
                                int slot = GetIntField(item, "Slot", -1);
                                if (removedSlots.Contains(slot))
                                {
                                    capturedMe.Add(new KeyValuePair<FieldInfo, object>(f, item));
                                    list.RemoveAt(i);
                                    removedEntries++;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CaptureAndRemoveAccessoryExtData ME: " + e.Message); }

            // 2) 捕获并清理 HairAccessoryCustomizer (HAC) 内存控制器中对应槽位条目
            try
            {
                Component[] comps = ctrl.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c == null) continue;
                    string tn = c.GetType().FullName ?? "";
                    if (tn.IndexOf("HairAccessory", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    // 先快照 HairAccessories[curCoord][slot]
                    try
                    {
                        FieldInfo haField = c.GetType().GetField("HairAccessories",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        IDictionary outerDict = haField != null ? haField.GetValue(c) as IDictionary : null;
                        if (outerDict != null && outerDict.Contains(curCoord))
                        {
                            IDictionary innerDict = outerDict[curCoord] as IDictionary;
                            if (innerDict != null)
                            {
                                foreach (int slot in removedSlots)
                                {
                                    if (innerDict.Contains(slot))
                                        capturedHac[slot] = innerDict[slot];
                                }
                            }
                        }
                    }
                    catch { }

                    MethodInfo rm = c.GetType().GetMethod("RemoveHairAccessoryInfo",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (rm != null)
                    {
                        ParameterInfo[] ps = rm.GetParameters();
                        foreach (int slot in removedSlots)
                        {
                            try
                            {
                                if (ps.Length == 1 && ps[0].ParameterType == typeof(int))
                                    rm.Invoke(c, new object[] { slot });
                                else if (ps.Length == 2 && ps[0].ParameterType == typeof(int) && ps[1].ParameterType == typeof(int))
                                    rm.Invoke(c, new object[] { curCoord, slot });
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CaptureAndRemoveAccessoryExtData HAC: " + e.Message); }

            return removedEntries;
        }

        /// <summary>
        /// 轻量内存撤销恢复饰品时，回插对应槽位的 MaterialEditor 与 HairAccessoryCustomizer 条目并仅刷新饰品材质（不触碰服装/头发/身体）。
        /// </summary>
        internal static void RestoreRemovedAccessoryExtData(
            ChaControl ctrl,
            int coordIdx,
            List<KeyValuePair<FieldInfo, object>> savedMe,
            Dictionary<int, object> savedHac)
        {
            if (ctrl == null) return;

            // 1) 回插 MaterialEditor 条目并只针对饰品轻量应用 LoadData(false, true, false)
            if (savedMe != null && savedMe.Count > 0)
            {
                try
                {
                    Type meCtrlType = ReflectionUtil.FindLoadedType("KK_Plugins.MaterialEditor.MaterialEditorCharaController");
                    if (meCtrlType != null)
                    {
                        MonoBehaviour meComp = ctrl.GetComponent(meCtrlType) as MonoBehaviour;
                        if (meComp != null)
                        {
                            for (int i = 0; i < savedMe.Count; i++)
                            {
                                FieldInfo f = savedMe[i].Key;
                                if (f == null) continue;
                                IList list = f.GetValue(meComp) as IList;
                                if (list != null) list.Add(savedMe[i].Value);
                            }
                            MethodInfo loadData = meCtrlType.GetMethod("LoadData",
                                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                                null, new Type[] { typeof(bool), typeof(bool), typeof(bool) }, null);
                            if (loadData != null)
                            {
                                IEnumerator cor = loadData.Invoke(meComp, new object[] { false, true, false }) as IEnumerator;
                                if (cor != null) meComp.StartCoroutine(cor);
                            }
                        }
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning("RestoreRemovedAccessoryExtData ME: " + e.Message); }
            }

            // 2) 回插 HairAccessoryCustomizer 条目并逐槽刷新
            if (savedHac != null && savedHac.Count > 0)
            {
                try
                {
                    Component[] comps = ctrl.GetComponents<Component>();
                    for (int i = 0; i < comps.Length; i++)
                    {
                        Component c = comps[i];
                        if (c == null) continue;
                        string tn = c.GetType().FullName ?? "";
                        if (tn.IndexOf("HairAccessory", StringComparison.OrdinalIgnoreCase) < 0) continue;

                        FieldInfo haField = c.GetType().GetField("HairAccessories",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        IDictionary outerDict = haField != null ? haField.GetValue(c) as IDictionary : null;
                        if (outerDict != null)
                        {
                            if (!outerDict.Contains(coordIdx))
                            {
                                Type[] gArgs = haField.FieldType.GetGenericArguments();
                                if (gArgs.Length == 2)
                                    outerDict[coordIdx] = Activator.CreateInstance(gArgs[1]);
                            }
                            IDictionary innerDict = outerDict.Contains(coordIdx) ? outerDict[coordIdx] as IDictionary : null;
                            if (innerDict != null)
                            {
                                MethodInfo updAcc = c.GetType().GetMethod("UpdateAccessory",
                                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                                    null, new Type[] { typeof(int), typeof(bool) }, null);
                                foreach (KeyValuePair<int, object> kv in savedHac)
                                {
                                    innerDict[kv.Key] = kv.Value;
                                    if (updAcc != null)
                                    {
                                        try { updAcc.Invoke(c, new object[] { kv.Key, true }); }
                                        catch { }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning("RestoreRemovedAccessoryExtData HAC: " + e.Message); }
            }
        }

        private static object ShallowCloneWithCoord(object item, int newCoord)
        {
            if (item == null) return null;
            try
            {
                MethodInfo mc = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mc == null) return null;
                object clone = mc.Invoke(item, null);
                if (clone == null) return null;
                FieldInfo cf = clone.GetType().GetField("CoordinateIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (cf != null) cf.SetValue(clone, newCoord);
                return clone;
            }
            catch { return null; }
        }

        private static bool ShouldKeepFromBefore(
            object item,
            bool takeFaceMat, bool takeEyeMat, bool takeBodyMat, bool takeHair,
            bool takeClothes, bool takeClothesAcc, bool takeHairAcc,
            HashSet<int> locks, bool hasManualLocks,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            if (item == null) return false;
            string ot = GetStringField(item, "ObjectType");
            if (ot == "Hair") return !takeHair;
            if (ot == "Clothing")
            {
                if (takeClothes) return false;
                if (accPlan != null && accPlan.TargetCoordCount > 0 && GetIntField(item, "CoordinateIndex", 0) >= accPlan.TargetCoordCount)
                    return false;
                return true;
            }
            if (ot == "Accessory")
            {
                int coord = GetIntField(item, "CoordinateIndex", 0);
                if (accPlan != null && accPlan.TargetCoordCount > 0 && coord >= accPlan.TargetCoordCount)
                    return false;
                if (!takeClothesAcc && !takeHairAcc) return true;
                if (takeClothesAcc && takeHairAcc && !hasManualLocks) return false;
                int slot = GetIntField(item, "Slot", -1);
                if (accPlan != null)
                {
                    HashSet<int> kept;
                    if (accPlan.BeforeKeptByCoord.TryGetValue(coord, out kept))
                        return kept.Contains(slot);
                }
                if (hasManualLocks && locks != null && locks.Contains(slot)) return true;
                return false;
            }
            int chKind = ClassifyCharacterMaterial(item);
            if (chKind == 1) return !takeEyeMat;
            if (chKind == 0) return !takeFaceMat;
            return !takeBodyMat;
        }

        private static bool ShouldTakeFromSrc(
            object item,
            bool takeFaceMat, bool takeEyeMat, bool takeBodyMat, bool takeHair,
            bool takeClothes, bool takeClothesAcc, bool takeHairAcc,
            HashSet<int> locks, bool hasManualLocks,
            AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            if (item == null) return false;
            string ot = GetStringField(item, "ObjectType");
            if (ot == "Hair") return takeHair;
            if (ot == "Clothing")
            {
                if (!takeClothes) return false;
                if (accPlan != null && accPlan.TargetCoordCount > 0 && GetIntField(item, "CoordinateIndex", 0) >= accPlan.TargetCoordCount)
                    return false;
                return true;
            }
            if (ot == "Accessory")
            {
                int coord = GetIntField(item, "CoordinateIndex", 0);
                if (accPlan != null && accPlan.TargetCoordCount > 0 && coord >= accPlan.TargetCoordCount)
                    return false;
                if (!takeClothesAcc && !takeHairAcc) return false;
                if (takeClothesAcc && takeHairAcc && !hasManualLocks) return true;
                int slot = GetIntField(item, "Slot", -1);
                if (accPlan != null)
                {
                    HashSet<int> taken;
                    if (accPlan.SrcTakenByCoord.TryGetValue(coord, out taken))
                        return taken.Contains(slot);
                }
                if (hasManualLocks && locks != null && locks.Contains(slot)) return false;
                return takeClothesAcc || takeHairAcc;
            }
            int chKind = ClassifyCharacterMaterial(item);
            if (chKind == 1) return takeEyeMat;
            if (chKind == 0) return takeFaceMat;
            return takeBodyMat;
        }

        private static void RemapAccessorySlotIfNeeded(object item, AccessoryMerger.CharacterAccMergePlan accPlan)
        {
            if (item == null || accPlan == null) return;
            if (GetStringField(item, "ObjectType") != "Accessory") return;
            try
            {
                int coord = GetIntField(item, "CoordinateIndex", 0);
                Dictionary<int, int> remap;
                if (!accPlan.SrcRemapByCoord.TryGetValue(coord, out remap) || remap == null || remap.Count == 0) return;
                int oldSlot = GetIntField(item, "Slot", -1);
                int newSlot;
                if (remap.TryGetValue(oldSlot, out newSlot))
                {
                    FieldInfo f = item.GetType().GetField("Slot", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f != null) f.SetValue(item, newSlot);
                }
            }
            catch { }
        }

        /// <summary>0=脸皮材质, 1=眼睛材质, 2=身体材质。</summary>
        private static int ClassifyCharacterMaterial(object item)
        {
            string matName = GetStringField(item, "MaterialName");
            if (string.IsNullOrEmpty(matName)) matName = GetStringField(item, "RendererName");
            if (string.IsNullOrEmpty(matName)) matName = GetStringField(item, "Renderer");
            if (string.IsNullOrEmpty(matName)) matName = GetStringField(item, "ProjectorName");
            if (string.IsNullOrEmpty(matName)) return 2;

            string lower = matName.ToLowerInvariant();
            for (int i = 0; i < EyeMatHints.Length; i++)
                if (lower.IndexOf(EyeMatHints[i], StringComparison.Ordinal) >= 0) return 1;
            for (int i = 0; i < FaceMatHints.Length; i++)
                if (lower.IndexOf(FaceMatHints[i], StringComparison.Ordinal) >= 0) return 0;
            for (int i = 0; i < BodyMatHints.Length; i++)
                if (lower.IndexOf(BodyMatHints[i], StringComparison.Ordinal) >= 0) return 2;
            return 2;
        }

        private static string GetStringField(object item, string name)
        {
            try
            {
                FieldInfo f = item.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null)
                {
                    object v = f.GetValue(item);
                    if (v != null) return Convert.ToString(v);
                }
            }
            catch { }
            return "";
        }

        private static int GetIntField(object item, string name, int fallback)
        {
            try
            {
                FieldInfo f = item.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null)
                {
                    object v = f.GetValue(item);
                    if (v != null) return Convert.ToInt32(v);
                }
            }
            catch { }
            return fallback;
        }

        private static void RemapTexIdIfNeeded(object item, Dictionary<int, int> remap)
        {
            if (item == null || remap == null || remap.Count == 0) return;
            try
            {
                FieldInfo f = item.GetType().GetField("TexID", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f == null) return;
                object v = f.GetValue(item);
                if (v == null) return;
                int oldId = Convert.ToInt32(v);
                int newId;
                if (remap.TryGetValue(oldId, out newId))
                {
                    if (f.FieldType == typeof(int?)) f.SetValue(item, (int?)newId);
                    else if (f.FieldType == typeof(int)) f.SetValue(item, newId);
                }
            }
            catch { }
        }

        private static IList DeserializeMeList(PluginData pd, string key, Type listType, MethodInfo deserMethod)
        {
            if (pd == null || pd.data == null) return null;
            object raw;
            if (!pd.data.TryGetValue(key, out raw)) return null;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                return deserMethod.MakeGenericMethod(listType).Invoke(null, new object[] { bytes }) as IList;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("MaterialEditor DeserializeMeList(" + key + "): " + e.Message);
                return null;
            }
        }

        private static int MergeTexDict(PluginData pd, Dictionary<int, byte[]> dst, MethodInfo deserMethod, int curMax)
        {
            if (pd == null || pd.data == null) return curMax;
            object raw;
            if (!pd.data.TryGetValue("TextureDictionary", out raw)) return curMax;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return curMax;
            try
            {
                Dictionary<int, byte[]> dict = deserMethod.MakeGenericMethod(typeof(Dictionary<int, byte[]>))
                    .Invoke(null, new object[] { bytes }) as Dictionary<int, byte[]>;
                if (dict != null)
                {
                    foreach (KeyValuePair<int, byte[]> kv in dict)
                    {
                        dst[kv.Key] = kv.Value;
                        if (kv.Key > curMax) curMax = kv.Key;
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("MaterialEditor MergeTexDict: " + e.Message); }
            return curMax;
        }

        private static void MergeTexDictWithRemap(
            PluginData pd,
            Dictionary<int, byte[]> dst,
            MethodInfo deserMethod,
            int nextId,
            Dictionary<int, int> remap)
        {
            if (pd == null || pd.data == null) return;
            object raw;
            if (!pd.data.TryGetValue("TextureDictionary", out raw)) return;
            byte[] bytes = raw as byte[];
            if (bytes == null || bytes.Length == 0) return;
            try
            {
                Dictionary<int, byte[]> dict = deserMethod.MakeGenericMethod(typeof(Dictionary<int, byte[]>))
                    .Invoke(null, new object[] { bytes }) as Dictionary<int, byte[]>;
                if (dict != null)
                {
                    foreach (KeyValuePair<int, byte[]> kv in dict)
                    {
                        if (!dst.ContainsKey(kv.Key))
                        {
                            dst[kv.Key] = kv.Value;
                        }
                        else
                        {
                            while (dst.ContainsKey(nextId)) nextId++;
                            dst[nextId] = kv.Value;
                            remap[kv.Key] = nextId;
                            nextId++;
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("MaterialEditor MergeTexDictWithRemap: " + e.Message); }
        }

        /// <summary>
        /// v0.11.2：服装卡单次合并时按槽位精准合并 HairAccessoryCustomizer (CoordinateHairAccessories)，
        /// 兼容「保留发饰」、「追加模式」及槽号顺位重映射。
        /// </summary>
        internal static void MergeCoordinateHac(
            ChaFileCoordinate dst,
            PluginData beforeHac,
            PluginData cardHac,
            bool takeHairAcc,
            HashSet<int> keptAccSlots,
            HashSet<int> takenSrcSlots,
            Dictionary<int, int> remappedSlots)
        {
            if (dst == null) return;
            try
            {
                if (!takeHairAcc)
                {
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, beforeHac);
                    return;
                }
                bool hasKept = keptAccSlots != null && keptAccSlots.Count > 0;
                bool hasRemap = remappedSlots != null && remappedSlots.Count > 0;
                if (!hasKept && !hasRemap && beforeHac == null)
                {
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, cardHac);
                    return;
                }
                if (beforeHac == null && cardHac == null)
                {
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, null);
                    return;
                }

                Type infoType = ReflectionUtil.FindLoadedType("KK_Plugins.HairAccessoryCustomizer+HairAccessoryController+HairAccessoryInfo");
                Type serializer = ReflectionUtil.FindLoadedType("MessagePack.MessagePackSerializer");
                if (infoType == null || serializer == null)
                {
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, cardHac ?? beforeHac);
                    return;
                }
                MethodInfo deser = ReflectionUtil.FindStaticGenericMethod(serializer, "Deserialize", typeof(byte[]));
                MethodInfo ser = ReflectionUtil.FindStaticGenericMethod(serializer, "Serialize", null);
                if (deser == null || ser == null)
                {
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, cardHac ?? beforeHac);
                    return;
                }

                Type dictType = typeof(Dictionary<,>).MakeGenericType(typeof(int), infoType);
                IDictionary merged = Activator.CreateInstance(dictType) as IDictionary;
                if (merged == null) return;

                if (beforeHac != null && beforeHac.data != null && hasKept)
                {
                    object raw;
                    if (beforeHac.data.TryGetValue("CoordinateHairAccessories", out raw))
                    {
                        byte[] bytes = raw as byte[];
                        if (bytes != null && bytes.Length > 0)
                        {
                            IDictionary bDict = deser.MakeGenericMethod(dictType).Invoke(null, new object[] { bytes }) as IDictionary;
                            if (bDict != null)
                            {
                                foreach (DictionaryEntry kv in bDict)
                                {
                                    int slot = Convert.ToInt32(kv.Key);
                                    if (keptAccSlots.Contains(slot)) merged[slot] = kv.Value;
                                }
                            }
                        }
                    }
                }

                if (cardHac != null && cardHac.data != null)
                {
                    object raw;
                    if (cardHac.data.TryGetValue("CoordinateHairAccessories", out raw))
                    {
                        byte[] bytes = raw as byte[];
                        if (bytes != null && bytes.Length > 0)
                        {
                            IDictionary cDict = deser.MakeGenericMethod(dictType).Invoke(null, new object[] { bytes }) as IDictionary;
                            if (cDict != null)
                            {
                                foreach (DictionaryEntry kv in cDict)
                                {
                                    int srcSlot = Convert.ToInt32(kv.Key);
                                    if (takenSrcSlots != null && !takenSrcSlots.Contains(srcSlot)) continue;
                                    int dstSlot = (remappedSlots != null && remappedSlots.ContainsKey(srcSlot))
                                        ? remappedSlots[srcSlot] : srcSlot;
                                    if (hasKept && keptAccSlots.Contains(dstSlot)) continue;
                                    merged[dstSlot] = kv.Value;
                                }
                            }
                        }
                    }
                }

                if (merged.Count == 0)
                {
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, null);
                    return;
                }
                byte[] packed = ser.MakeGenericMethod(dictType).Invoke(null, new object[] { merged }) as byte[];
                if (packed != null)
                {
                    PluginData outPd = new PluginData();
                    outPd.version = cardHac != null ? cardHac.version : (beforeHac != null ? beforeHac.version : 0);
                    outPd.data = new Dictionary<string, object>();
                    outPd.data["CoordinateHairAccessories"] = packed;
                    ExtendedSave.SetExtendedDataById(dst, HairAccId, outPd);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("MergeCoordinateHac: " + e.Message);
                ExtendedSave.SetExtendedDataById(dst, HairAccId, takeHairAcc ? cardHac : beforeHac);
            }
        }
    }
}
