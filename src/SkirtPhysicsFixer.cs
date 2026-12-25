using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Studio;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.11.1 Studio 裙摆物理与骨骼轻量事件收敛器：
    /// - 阶段 0（服装实际重载当帧，早于新服装 DynamicBone.Start()）：
    ///   · 仅复位不受原版 ShapeBody 体型滑条驱动的裙摆关节骨 cf_j_sk_00_00..07_05（杜绝旧裙上帧物理弯曲姿态被新裙烘焙进初始旋转）；
    ///   · 严禁篡改受原版 ShapeBodyInfoFemale（臀围/腰围/大腿滑条）直接驱动的父节点 cf_d_sk_* 缩放；
    ///   · 立即同步 OCIChar.skirtDynamic 与 Studio 裙摆 FK 状态。
    /// - 阶段 1（轻量事件驱动，取消固定 8+1 帧盲等）：
    ///   · 等待 1 帧让新服装 DynamicBone.Start() 与 KK_Colliders.LateUpdate() 完成；
    ///   · 仅当检测到 DBDECharaController.IsLoading == true 时等待其收尾（上限 20 帧）后再留 1 帧结算；
    ///   · 仅清理 m_Colliders 中的已销毁 null 悬空引用（不再全量覆写碰撞体列表），触发 KK_Colliders 同步；
    ///   · 仅对确实发生粒子表空或初始旋转漂移的裙摆重建并唤醒 Performancer，健康裙摆零干扰。
    /// </summary>
    internal static class SkirtPhysicsFixer
    {
        private static readonly Dictionary<int, Coroutine> _pendingByChar = new Dictionary<int, Coroutine>();

        private static bool _refInit;
        private static FieldInfo _dbParticlesField;
        private static FieldInfo _particleTransformField;
        private static FieldInfo _particleInitPosField;
        private static FieldInfo _particleInitRotField;
        private static MethodInfo _dbSetupParticlesMethod;
        private static MethodInfo _dbUpdateParametersMethod;
        private static Type _abmxCtrlType;
        private static MethodInfo _abmxGetModifierMethod;
        private static PropertyInfo _abmxCoordModsProp;
        private static FieldInfo _abmxScaleModField;
        private static FieldInfo _abmxPosModField;
        private static FieldInfo _abmxRotModField;
        private static Type _collidersCtrlType;
        private static MethodInfo _collidersApplySkirtMethod;
        private static Type _dbdeCtrlType;
        private static PropertyInfo _dbdeIsLoadingProp;

        private static void EnsureReflection()
        {
            if (_refInit) return;
            _refInit = true;
            try
            {
                _dbParticlesField = typeof(DynamicBone).GetField("m_Particles",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _dbSetupParticlesMethod = typeof(DynamicBone).GetMethod("SetupParticles",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _dbUpdateParametersMethod = typeof(DynamicBone).GetMethod("UpdateParameters",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Type particleType = typeof(DynamicBone).GetNestedType("Particle",
                    BindingFlags.Public | BindingFlags.NonPublic);
                if (particleType != null)
                {
                    _particleTransformField = particleType.GetField("m_Transform",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _particleInitPosField = particleType.GetField("m_InitLocalPosition",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _particleInitRotField = particleType.GetField("m_InitLocalRotation",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
            }
            catch { }

            try
            {
                _abmxCtrlType = ReflectionUtil.FindLoadedType("KKABMX.Core.BoneController");
                if (_abmxCtrlType != null)
                {
                    _abmxGetModifierMethod = _abmxCtrlType.GetMethod("GetModifier",
                        BindingFlags.Instance | BindingFlags.Public, null, new Type[] { typeof(string) }, null);
                }
                Type bmType = ReflectionUtil.FindLoadedType("KKABMX.Core.BoneModifier");
                if (bmType != null)
                {
                    _abmxCoordModsProp = bmType.GetProperty("CoordinateModifiers",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                Type bmdType = ReflectionUtil.FindLoadedType("KKABMX.Core.BoneModifierData");
                if (bmdType != null)
                {
                    _abmxScaleModField = bmdType.GetField("ScaleModifier",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _abmxPosModField = bmdType.GetField("PositionModifier",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _abmxRotModField = bmdType.GetField("RotationModifier",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
            }
            catch { }

            try
            {
                _collidersCtrlType = ReflectionUtil.FindLoadedType("KK_Plugins.Colliders+ColliderController");
                if (_collidersCtrlType != null)
                {
                    _collidersApplySkirtMethod = _collidersCtrlType.GetMethod("ApplySkirtColliders",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
            }
            catch { }

            try
            {
                _dbdeCtrlType = ReflectionUtil.FindLoadedType("DynamicBoneDistributionEditor.DBDECharaController");
                if (_dbdeCtrlType != null)
                {
                    _dbdeIsLoadingProp = _dbdeCtrlType.GetProperty("IsLoading",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
            }
            catch { }
        }

        private static bool IsDbdeLoading(ChaControl ctrl)
        {
            if (ctrl == null || _dbdeCtrlType == null || _dbdeIsLoadingProp == null) return false;
            try
            {
                Component c = ctrl.GetComponent(_dbdeCtrlType);
                if (c == null) return false;
                object val = _dbdeIsLoadingProp.GetValue(c, null);
                return val is bool && (bool)val;
            }
            catch { return false; }
        }

        internal static void OnAfterReload(OCIChar ch)
        {
            if (ch == null || ch.charInfo == null) return;
            if (!ReflectionUtil.InStudioNow()) return;

            try
            {
                EnsureReflection();
                bool fkOn = IsSkirtFkEnabled(ch);
                if (!fkOn)
                {
                    // 仅复位不受原版 ShapeBody 影响的 cf_j_sk_* 关节骨；绝不破坏 cf_d_sk_* 的臀腰体型缩放
                    ResetPristineSkirtJoints(ch.charInfo, null);
                }
                if (ch.charInfo.objClothes != null)
                {
                    try { ch.skirtDynamic = AddObjectFemale.GetSkirtDynamic(ch.charInfo.objClothes); } catch { }
                }
                try { ch.ActiveFK(OIBoneInfo.BoneGroup.Skirt, fkOn, true); } catch { }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SkirtPhysicsFixer.OnAfterReload immediate: " + e.Message);
            }

            ScheduleRepair(ch);
        }

        internal static void ScheduleRepair(OCIChar ch)
        {
            if (ch == null || ch.charInfo == null) return;
            if (!ReflectionUtil.InStudioNow()) return;
            try
            {
                Studio.Studio inst = Studio.Studio.Instance;
                if (inst == null) return;

                int key = ch.charInfo.GetInstanceID();
                Coroutine prev;
                if (_pendingByChar.TryGetValue(key, out prev) && prev != null)
                {
                    try { inst.StopCoroutine(prev); } catch { }
                }
                _pendingByChar[key] = inst.StartCoroutine(RepairAfterSettle(ch, key));
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SkirtPhysicsFixer.ScheduleRepair: " + e.Message);
            }
        }

        private static IEnumerator RepairAfterSettle(OCIChar ch, int key)
        {
            EnsureReflection();

            // 仅等待 1 帧让新服装 DynamicBone.Start() 与 KK_Colliders.LateUpdate() 完成；
            // 若检测到 DBDE 正在异步载入（IsLoading == true），再按事件等到加载收尾（上限 20 帧）
            yield return null;
            int waited = 1;
            bool dbdeWasLoading = false;
            while (waited < 20 && ch != null && ch.charInfo != null && IsDbdeLoading(ch.charInfo))
            {
                dbdeWasLoading = true;
                yield return null;
                waited++;
            }
            if (dbdeWasLoading)
            {
                // 给 DBDE ReSetupContinuer 留 1 帧完成 SetupParticles
                yield return null;
                waited++;
            }

            List<DynamicBone> skirtDbs = null;
            bool skirtFkOn = false;
            try
            {
                skirtDbs = SyncAndCleanSkirts(ch, out skirtFkOn);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SkirtPhysicsFixer.SyncAndCleanSkirts: " + e.Message);
            }

            if (skirtDbs == null || skirtDbs.Count == 0 || skirtFkOn)
            {
                _pendingByChar.Remove(key);
                yield break;
            }

            // 若有 KK_Colliders 刚被触发同步，留 1 帧等其 LateUpdate 生效后再做只读健康检查
            if (_collidersCtrlType != null && _collidersApplySkirtMethod != null)
            {
                yield return null;
                waited++;
            }

            _pendingByChar.Remove(key);

            try
            {
                int rebuiltCount;
                int healthyCount;
                HealDriftedOnly(ch, skirtDbs, out rebuiltCount, out healthyCount);
                if (rebuiltCount > 0)
                {
                    Plugin.Log.LogDebug("SkirtPhysicsFixer: waited=" + waited + "f skirts=" + skirtDbs.Count
                        + " rebuilt=" + rebuiltCount + " healthy=" + healthyCount);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SkirtPhysicsFixer.HealDriftedOnly: " + e.Message);
            }
        }

        private static bool IsSkirtFkEnabled(OCIChar ch)
        {
            return ch != null
                && ch.oiCharInfo != null
                && ch.oiCharInfo.enableFK
                && ch.oiCharInfo.activeFK != null
                && ch.oiCharInfo.activeFK.Length > 6
                && ch.oiCharInfo.activeFK[6];
        }

        private static List<DynamicBone> SyncAndCleanSkirts(OCIChar ch, out bool skirtFkOn)
        {
            skirtFkOn = false;
            if (ch == null || ch.charInfo == null) return null;
            ChaControl ctrl = ch.charInfo;
            if (ctrl.objClothes == null || ctrl.objBodyBone == null) return null;

            EnsureReflection();

            DynamicBone[] studioSkirts = null;
            try
            {
                studioSkirts = AddObjectFemale.GetSkirtDynamic(ctrl.objClothes);
                ch.skirtDynamic = studioSkirts;
            }
            catch { }

            List<DynamicBone> skirtDbs = CollectSkirtDynamicBones(ctrl, studioSkirts);
            for (int i = 0; i < skirtDbs.Count; i++)
            {
                DynamicBone db = skirtDbs[i];
                if (db == null || db.m_Colliders == null) continue;
                // 仅清理已销毁的 null 悬空引用，不覆盖原版 LoadCharaFbxDataAsync / KK_Colliders 的碰撞体配置
                for (int c = db.m_Colliders.Count - 1; c >= 0; c--)
                {
                    if (db.m_Colliders[c] == null) db.m_Colliders.RemoveAt(c);
                }
            }

            skirtFkOn = IsSkirtFkEnabled(ch);
            try { ch.ActiveFK(OIBoneInfo.BoneGroup.Skirt, skirtFkOn, true); } catch { }

            TriggerKkCollidersSkirtSync(ctrl);
            return skirtDbs;
        }

        private static void HealDriftedOnly(OCIChar ch, List<DynamicBone> skirtDbs, out int rebuiltCount, out int healthyCount)
        {
            rebuiltCount = 0;
            healthyCount = 0;
            if (ch == null || ch.charInfo == null || skirtDbs == null || skirtDbs.Count == 0) return;
            if (IsSkirtFkEnabled(ch)) return;

            ChaControl ctrl = ch.charInfo;
            Component abmxCtrl = _abmxCtrlType != null ? ctrl.GetComponent(_abmxCtrlType) : null;
            int coordIdx = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;

            for (int i = 0; i < skirtDbs.Count; i++)
            {
                DynamicBone db = skirtDbs[i];
                if (db == null) continue;
                try
                {
                    if (!NeedsParticleRebuildOrDrifted(db, ctrl.sex, abmxCtrl, coordIdx))
                    {
                        healthyCount++;
                        continue;
                    }

                    bool wasEnabled = db.enabled;
                    ResetPristineSkirtJoints(ctrl, db.m_Root);
                    if (_dbSetupParticlesMethod != null)
                        _dbSetupParticlesMethod.Invoke(db, null);
                    if (_dbUpdateParametersMethod != null)
                        _dbUpdateParametersMethod.Invoke(db, null);
                    db.ResetParticlesPosition();

                    if (wasEnabled && db.gameObject.activeInHierarchy)
                    {
                        db.enabled = false;
                        db.enabled = true;
                    }
                    rebuiltCount++;
                }
                catch { }
            }
        }

        private static bool IsSkirtBoneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith("cf_d_sk_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("cf_j_sk_", StringComparison.OrdinalIgnoreCase)
                || name.IndexOf("skirt", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryGetVanillaFemaleSkirtJointRestPos(string name, out Vector3 restPos)
        {
            restPos = Vector3.zero;
            if (string.IsNullOrEmpty(name) || name.Length != 13) return false;
            if (!name.StartsWith("cf_j_sk_0", StringComparison.Ordinal)) return false;
            char chain = name[9];
            if (chain < '0' || chain > '7') return false;
            if (name[10] != '_' || name[11] != '0') return false;
            char seg = name[12];
            if (seg == '0') { restPos = Vector3.zero; return true; }
            if (seg == '1' || seg == '2') { restPos = new Vector3(0f, -0.08f, 0f); return true; }
            if (seg >= '3' && seg <= '5') { restPos = new Vector3(0f, -0.11f, 0f); return true; }
            return false;
        }

        private static void ResetPristineSkirtJoints(ChaControl ctrl, Transform scopeRoot)
        {
            if (ctrl == null || ctrl.objBodyBone == null || ctrl.sex != 1) return;
            try
            {
                Component abmxCtrl = _abmxCtrlType != null ? ctrl.GetComponent(_abmxCtrlType) : null;
                int coordIdx = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;

                Transform root = scopeRoot != null ? scopeRoot : ctrl.objBodyBone.transform;
                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    Transform tr = transforms[i];
                    if (tr == null) continue;
                    Vector3 restPos;
                    if (!TryGetVanillaFemaleSkirtJointRestPos(tr.name, out restPos)) continue;

                    if (!HasActiveAbmxChannel(abmxCtrl, tr.name, coordIdx, 0))
                    {
                        if ((tr.localScale - Vector3.one).sqrMagnitude > 1e-6f)
                            tr.localScale = Vector3.one;
                    }
                    if (!HasActiveAbmxChannel(abmxCtrl, tr.name, coordIdx, 1))
                    {
                        if ((tr.localPosition - restPos).sqrMagnitude > 1e-6f)
                            tr.localPosition = restPos;
                    }
                    if (!HasActiveAbmxChannel(abmxCtrl, tr.name, coordIdx, 2))
                    {
                        if (Quaternion.Angle(tr.localRotation, Quaternion.identity) > 0.05f)
                            tr.localRotation = Quaternion.identity;
                    }
                }
            }
            catch { }
        }

        /// <summary>channel: 0=Scale, 1=Position, 2=Rotation。</summary>
        private static bool HasActiveAbmxChannel(Component abmxCtrl, string boneName, int coordIdx, int channel)
        {
            if (abmxCtrl == null || _abmxGetModifierMethod == null || _abmxCoordModsProp == null)
                return false;
            try
            {
                object mod = _abmxGetModifierMethod.Invoke(abmxCtrl, new object[] { boneName });
                if (mod == null) return false;
                Array arr = _abmxCoordModsProp.GetValue(mod, null) as Array;
                if (arr == null || arr.Length == 0) return false;
                int idx = (arr.Length == 1) ? 0 : (coordIdx >= 0 && coordIdx < arr.Length ? coordIdx : 0);
                object data = arr.GetValue(idx);
                if (data == null) return false;

                if (channel == 0 && _abmxScaleModField != null)
                {
                    object v = _abmxScaleModField.GetValue(data);
                    if (v is Vector3) return (((Vector3)v) - Vector3.one).sqrMagnitude > 1e-5f;
                }
                else if (channel == 1 && _abmxPosModField != null)
                {
                    object v = _abmxPosModField.GetValue(data);
                    if (v is Vector3) return ((Vector3)v).sqrMagnitude > 1e-6f;
                }
                else if (channel == 2 && _abmxRotModField != null)
                {
                    object v = _abmxRotModField.GetValue(data);
                    if (v is Vector3) return ((Vector3)v).sqrMagnitude > 1e-4f;
                }
                return false;
            }
            catch { return false; }
        }

        private static List<DynamicBone> CollectSkirtDynamicBones(ChaControl ctrl, DynamicBone[] studioSkirts)
        {
            List<DynamicBone> list = new List<DynamicBone>();
            HashSet<DynamicBone> seen = new HashSet<DynamicBone>();

            if (studioSkirts != null)
            {
                for (int i = 0; i < studioSkirts.Length; i++)
                {
                    DynamicBone db = studioSkirts[i];
                    if (db != null && seen.Add(db)) list.Add(db);
                }
            }

            GameObject[] clothes = ctrl.objClothes;
            int maxIdx = Math.Min(2, clothes.Length);
            for (int ci = 0; ci < maxIdx; ci++)
            {
                GameObject go = clothes[ci];
                if (go == null) continue;
                DynamicBone[] dbs = go.GetComponentsInChildren<DynamicBone>(true);
                if (dbs == null) continue;
                for (int i = 0; i < dbs.Length; i++)
                {
                    DynamicBone db = dbs[i];
                    if (db == null || db.m_Root == null) continue;
                    if (!IsSkirtBoneName(db.m_Root.name)) continue;
                    if (seen.Add(db)) list.Add(db);
                }
            }
            return list;
        }

        private static void TriggerKkCollidersSkirtSync(ChaControl ctrl)
        {
            if (_collidersCtrlType == null || _collidersApplySkirtMethod == null) return;
            try
            {
                Component c = ctrl.GetComponent(_collidersCtrlType);
                if (c != null) _collidersApplySkirtMethod.Invoke(c, null);
            }
            catch { }
        }

        private static bool NeedsParticleRebuildOrDrifted(DynamicBone db, byte sex, Component abmxCtrl, int coordIdx)
        {
            if (_dbParticlesField == null) return false;
            try
            {
                IList particles = _dbParticlesField.GetValue(db) as IList;
                if (particles == null || particles.Count == 0) return true;
                for (int i = 0; i < particles.Count; i++)
                {
                    object p = particles[i];
                    if (p == null) return true;
                    Transform tr = _particleTransformField != null ? (_particleTransformField.GetValue(p) as Transform) : null;
                    if (i == 0 && tr == null) return true;
                    if (tr == null || sex != 1) continue;

                    Vector3 restPos;
                    if (!TryGetVanillaFemaleSkirtJointRestPos(tr.name, out restPos)) continue;

                    if (_particleInitRotField != null && !HasActiveAbmxChannel(abmxCtrl, tr.name, coordIdx, 2))
                    {
                        object rotObj = _particleInitRotField.GetValue(p);
                        if (rotObj is Quaternion && Quaternion.Angle((Quaternion)rotObj, Quaternion.identity) > 0.5f)
                            return true;
                    }
                    if (_particleInitPosField != null && !HasActiveAbmxChannel(abmxCtrl, tr.name, coordIdx, 1))
                    {
                        object posObj = _particleInitPosField.GetValue(p);
                        if (posObj is Vector3 && (((Vector3)posObj) - restPos).sqrMagnitude > 1e-5f)
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
