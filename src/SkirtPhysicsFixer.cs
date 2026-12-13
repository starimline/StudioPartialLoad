using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Studio;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.9.9 Studio 裙摆物理与骨骼两步式自愈器：
    /// 根因：Studio 中 ChaControl.Reload 复用持久的 p_cf_body_bone，连续多次 ChangeChara / 换装（含全选直通）时，
    /// 若 cf_j_sk_00_00..07_05 在 DynamicBone.Start()/SetupParticles() 或 DBDE ReSetup 执行瞬间仍残留上帧物理弯曲的
    /// localPosition/localRotation，DynamicBone 会把弯曲姿态永久烘焙为 Particle.m_InitLocalPosition/m_InitLocalRotation，
    /// 后续反复换卡逐次叠加向内塌陷穿模；同时 DBDE 在 Studio 中延迟多段协程收尾、KK_Colliders.ApplySkirtColliders()
    /// 需到当帧 LateUpdate() 才生效、Performancer 开启 OptimiseDynamicBones 后不会自动重新模拟。
    /// 策略（零每帧开销）：
    /// - 阶段 0（服装实际重载当帧，早于新服装 DynamicBone.Start()）：当裙摆 FK 未开启时，把非 ABMX 控制的 cf_j_sk_* 恢复至原版纯净基准姿态；
    /// - 阶段 1（等待 ≥8 帧且 DBDECharaController.IsLoading == false，上限 20 帧）分两帧执行：
    ///   · 帧 N：刷新 skirtDynamic、清理非 ABMX 的 cf_d_sk_* 缩放、仅白名单（cf_hit_*/cm_hit_*）补齐原版碰撞体、同步裙摆 FK，并触发 KK_Colliders 同步；
    ///   · yield return null（让 KK_Colliders.LateUpdate() 先完成腿部碰撞体与 FreezeAxis 恢复）；
    ///   · 帧 N+1：仅对确实发生漂移或粒子表异常的裙摆（needsRebuild == true）执行纯净复位 + SetupParticles + UpdateParameters + ResetParticlesPosition + Performancer 唤醒，健康裙摆不强行归零重落。
    /// </summary>
    internal static class SkirtPhysicsFixer
    {
        private static readonly Dictionary<int, Coroutine> _pendingByChar = new Dictionary<int, Coroutine>();

        // 缓存反射句柄，避免每次修复重复反射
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

        /// <summary>
        /// 阶段 0 + 调度阶段 1：在 ChangeChara / LoadClothesFile 结束当帧立即调用，
        /// 先于新服装 DynamicBone.Start() 把裙摆关节骨复位到纯净基准，再调度两步式阶段 1 自愈。
        /// </summary>
        internal static void OnAfterReload(OCIChar ch)
        {
            if (ch == null || ch.charInfo == null) return;
            if (!ReflectionUtil.InStudioNow()) return;

            try
            {
                EnsureReflection();
                if (!IsSkirtFkEnabled(ch))
                {
                    ResetPristineSkirtJoints(ch.charInfo, null);
                    ResetUncontrolledSkirtBoneScales(ch.charInfo);
                }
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

            // 至少等待 8 帧，并轮询确认 DBDECharaController.IsLoading == false（上限 20 帧），
            // 确保 DBDE.LoadData + ReSetupContinuer + ApplyCurrentDelayed 与 KKABMX 全部收尾
            int waited = 0;
            for (int f = 0; f < 8; f++)
            {
                yield return null;
                waited++;
            }
            while (waited < 20 && ch != null && ch.charInfo != null && IsDbdeLoading(ch.charInfo))
            {
                yield return null;
                waited++;
            }

            List<DynamicBone> skirtDbs = null;
            int vanillaColCount = 0;
            bool skirtFkOn = false;

            // 帧 N：刷新 skirtDynamic、清理非 ABMX 缩放、白名单补齐原版碰撞体、同步 FK，并触发 KK_Colliders 同步
            try
            {
                skirtDbs = PrepareFrameN(ch, out vanillaColCount, out skirtFkOn);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SkirtPhysicsFixer.PrepareFrameN: " + e.Message);
            }

            if (skirtDbs == null || skirtDbs.Count == 0 || skirtFkOn)
            {
                _pendingByChar.Remove(key);
                Plugin.Log.LogDebug("SkirtPhysicsFixer: waited=" + waited + "f skirts="
                    + (skirtDbs != null ? skirtDbs.Count : 0) + " vanillaCol=" + vanillaColCount
                    + (skirtFkOn ? " fk=ON" : " skipped"));
                yield break;
            }

            // 等待 1 帧，确保 KK_Colliders.LateUpdate() 先完成 LegColliders 同步与 cf_j_sk_00_00.m_FreezeAxis 恢复
            yield return null;

            _pendingByChar.Remove(key);

            // 帧 N+1：仅对确实发生漂移或粒子表异常的裙摆执行重建唤醒，不无故强行归零健康裙摆
            try
            {
                int rebuiltCount;
                int healthyCount;
                HealDriftedFrameN1(ch, skirtDbs, out rebuiltCount, out healthyCount);
                Plugin.Log.LogDebug("SkirtPhysicsFixer: waited=" + waited + "f skirts=" + skirtDbs.Count
                    + " rebuilt=" + rebuiltCount + " healthy=" + healthyCount + " vanillaCol=" + vanillaColCount);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("SkirtPhysicsFixer.HealDriftedFrameN1: " + e.Message);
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

        private static List<DynamicBone> PrepareFrameN(OCIChar ch, out int vanillaColCount, out bool skirtFkOn)
        {
            vanillaColCount = 0;
            skirtFkOn = false;
            if (ch == null || ch.charInfo == null) return null;
            ChaControl ctrl = ch.charInfo;
            if (ctrl.objClothes == null || ctrl.objBodyBone == null) return null;

            EnsureReflection();

            // 1) 刷新 Studio OCIChar.skirtDynamic（补齐 HandleCoordinate 未同步的数组引用）
            DynamicBone[] studioSkirts = null;
            try
            {
                studioSkirts = AddObjectFemale.GetSkirtDynamic(ctrl.objClothes);
                ch.skirtDynamic = studioSkirts;
            }
            catch { }

            // 2) 清理 p_cf_body_bone 上未被当前卡 KKABMX 控制的 cf_d_sk_* 残留缩放
            ResetUncontrolledSkirtBoneScales(ctrl);

            // 3) 收集当前服装上的全部裙摆 DynamicBone（含 Top 连衣裙与 Bot 下装裙摆）
            List<DynamicBone> skirtDbs = CollectSkirtDynamicBones(ctrl, studioSkirts);

            // 4) 仅白名单重新绑定活体 p_cf_body_bone 的原版腿/臀 DynamicBoneCollider（cf_hit_* / cm_hit_*）
            if (skirtDbs.Count > 0)
            {
                List<DynamicBoneCollider> vanillaBodyColliders = CollectVanillaBodyColliders(ctrl.objBodyBone);
                vanillaColCount = vanillaBodyColliders.Count;
                for (int i = 0; i < skirtDbs.Count; i++)
                {
                    DynamicBone db = skirtDbs[i];
                    if (db == null) continue;
                    RebindColliders(db, vanillaBodyColliders);
                }
            }

            // 5) 同步 Studio 裙摆 FK 开关
            skirtFkOn = IsSkirtFkEnabled(ch);
            try
            {
                ch.ActiveFK(OIBoneInfo.BoneGroup.Skirt, skirtFkOn, true);
            }
            catch { }

            // 6) 通知 KK_Colliders 按当前角色自身开关重新同步腿部碰撞体（当帧 LateUpdate 生效）
            TriggerKkCollidersSkirtSync(ctrl);

            return skirtDbs;
        }

        private static void HealDriftedFrameN1(OCIChar ch, List<DynamicBone> skirtDbs, out int rebuiltCount, out int healthyCount)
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
                    bool needsRebuild = NeedsParticleRebuildOrDrifted(db, ctrl.sex, abmxCtrl, coordIdx);
                    if (!needsRebuild)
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

                    // 唤醒 Performancer（OptimiseDynamicBones=true 时仅 OnEnable 会重置 9 帧结算计数）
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

        /// <summary>
        /// 校验女体原版 p_cf_body_bone 裙摆链关节 cf_j_sk_0[0-7]_0[0-5] 的精确基准局部坐标
        /// （源自 abdata/chara/oo_base.unity3d；所有 cf_j_sk_XX_YY 基准旋转均为 Quaternion.identity、缩放为 Vector3.one，
        /// 且不受原版 ShapeBody 体型滑条影响，体型滑条仅驱动父节点 cf_d_sk_XX_00）。
        /// </summary>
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

        private static void ResetUncontrolledSkirtBoneScales(ChaControl ctrl)
        {
            try
            {
                Component abmxCtrl = _abmxCtrlType != null ? ctrl.GetComponent(_abmxCtrlType) : null;
                int coordIdx = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;

                Transform[] bodyTransforms = ctrl.objBodyBone.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < bodyTransforms.Length; i++)
                {
                    Transform tr = bodyTransforms[i];
                    if (tr == null) continue;
                    string bname = tr.name;
                    if (string.IsNullOrEmpty(bname) || !bname.StartsWith("cf_d_sk_", StringComparison.Ordinal))
                        continue;

                    if ((tr.localScale - Vector3.one).sqrMagnitude <= 1e-6f)
                        continue;

                    if (HasActiveAbmxChannel(abmxCtrl, bname, coordIdx, 0))
                        continue;

                    tr.localScale = Vector3.one;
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

            // 连衣裙（objClothes[0]）与下装（objClothes[1]）上的裙摆 DynamicBone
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

        private static List<DynamicBoneCollider> CollectVanillaBodyColliders(GameObject objBodyBone)
        {
            List<DynamicBoneCollider> result = new List<DynamicBoneCollider>();
            DynamicBoneCollider[] all = objBodyBone.GetComponentsInChildren<DynamicBoneCollider>(true);
            if (all == null) return result;
            for (int i = 0; i < all.Length; i++)
            {
                DynamicBoneCollider c = all[i];
                if (c == null || c.gameObject == null) continue;
                string cname = c.gameObject.name;
                if (string.IsNullOrEmpty(cname)) continue;
                // 仅白名单收集原版腿/臀碰撞体（cf_hit_* / cm_hit_*），杜绝误绑 BetterPenetration 等第三方碰撞体
                if (!cname.StartsWith("cf_hit_", StringComparison.Ordinal)
                    && !cname.StartsWith("cm_hit_", StringComparison.Ordinal))
                    continue;
                result.Add(c);
            }
            return result;
        }

        private static void RebindColliders(DynamicBone db, List<DynamicBoneCollider> bodyColliders)
        {
            if (db.m_Colliders == null)
                db.m_Colliders = new List<DynamicBoneCollider>();

            // 先清理已销毁的空引用
            for (int i = db.m_Colliders.Count - 1; i >= 0; i--)
            {
                if (db.m_Colliders[i] == null) db.m_Colliders.RemoveAt(i);
            }

            if (bodyColliders == null || bodyColliders.Count == 0) return;
            HashSet<DynamicBoneCollider> existing = new HashSet<DynamicBoneCollider>(db.m_Colliders);
            for (int i = 0; i < bodyColliders.Count; i++)
            {
                DynamicBoneCollider c = bodyColliders[i];
                if (c != null && existing.Add(c))
                    db.m_Colliders.Add(c);
            }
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
                    // 末梢虚拟粒子 m_Transform 为 null 属于正常情况，但根节点 [0] 必须非空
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
