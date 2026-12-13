using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using Studio;
using UnityEngine;

namespace StudioPartialLoad
{
    internal static class ReflectionUtil
    {
        private static readonly Dictionary<string, Type> TypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Assembly> AssemblyCache = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static bool _accApiResolved;
        private static MethodInfo _getAccObjMethod;

        /// <summary>启动时一次性识别进程是否为 CharaStudio（避免在 Maker 中访问 Studio.Studio.Instance 触发 FindObjectOfType 全场景扫描）。</summary>
        internal static readonly bool IsStudioProcess =
            !string.IsNullOrEmpty(Paths.ProcessName)
            && Paths.ProcessName.IndexOf("Studio", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>零开销判断是否处于 CharaStudio 运行中（绝不调用会触发 FindObjectOfType 的 Singleton.get_Instance）。</summary>
        internal static bool InStudioNow()
        {
            if (!IsStudioProcess) return false;
            try { return Singleton<Studio.Studio>.IsInstance(); }
            catch { return false; }
        }

        internal static Type FindLoadedType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            Type cached;
            if (TypeCache.TryGetValue(fullName, out cached)) return cached;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    Type t = assemblies[i].GetType(fullName, false);
                    if (t != null)
                    {
                        TypeCache[fullName] = t;
                        return t;
                    }
                }
                catch { }
            }
            return null;
        }

        internal static Assembly FindAssembly(string nameExact)
        {
            if (string.IsNullOrEmpty(nameExact)) return null;
            Assembly cached;
            if (AssemblyCache.TryGetValue(nameExact, out cached)) return cached;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    if (string.Equals(assemblies[i].GetName().Name, nameExact, StringComparison.OrdinalIgnoreCase))
                    {
                        AssemblyCache[nameExact] = assemblies[i];
                        return assemblies[i];
                    }
                }
                catch { }
            }
            return null;
        }

        internal static Assembly FindAssemblyContaining(string substring)
        {
            if (string.IsNullOrEmpty(substring)) return null;
            Assembly cached;
            if (AssemblyCache.TryGetValue("*" + substring, out cached)) return cached;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    string n = assemblies[i].GetName().Name;
                    if (n != null && n.IndexOf(substring, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        AssemblyCache["*" + substring] = assemblies[i];
                        return assemblies[i];
                    }
                }
                catch { }
            }
            return null;
        }

        internal static MethodInfo FindStaticGenericMethod(Type type, string name, Type firstArg)
        {
            if (type == null) return null;
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (m.Name != name || !m.IsGenericMethodDefinition) continue;
                if (m.GetGenericArguments().Length != 1) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != 1) continue;
                if (firstArg == null ? ps[0].ParameterType.IsGenericParameter : ps[0].ParameterType == firstArg) return m;
            }
            return null;
        }

        internal static object GetMember(object obj, string name, bool isField)
        {
            if (obj == null) return null;
            Type t = obj.GetType();
            if (isField)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return f != null ? f.GetValue(obj) : null;
            }
            PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return p != null ? p.GetValue(obj, null) : null;
        }

        internal static OCIChar FirstSelectedStudioChar()
        {
            if (!InStudioNow()) return null;
            try
            {
                if (!Singleton<GuideObjectManager>.IsInstance()) return null;
                GuideObjectManager gom = Singleton<GuideObjectManager>.Instance;
                if (gom == null) return null;
                int[] keys = gom.selectObjectKey;
                if (keys != null)
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        OCIChar ch = Studio.Studio.GetCtrlInfo(keys[i]) as OCIChar;
                        if (ch != null) return ch;
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// 零反射 + 零 FindObjectOfType 直读 Maker 当前角色（使用 IsStudioProcess 与 Singleton.IsInstance()，彻底消除 Maker 开窗掉帧）。
        /// </summary>
        internal static ChaControl MakerChaCtrl()
        {
            if (IsStudioProcess) return null;
            try
            {
                if (!Singleton<ChaCustom.CustomBase>.IsInstance()) return null;
                ChaCustom.CustomBase cb = Singleton<ChaCustom.CustomBase>.Instance;
                return cb != null ? cb.chaCtrl : null;
            }
            catch { return null; }
        }

        internal static bool InMakerNow()
        {
            return MakerChaCtrl() != null;
        }

        /// <summary>统一获取当前活动角色（Studio 选中角色优先，回退 Maker 当前角色）。</summary>
        internal static ChaControl ActiveChaControl()
        {
            OCIChar sc = FirstSelectedStudioChar();
            if (sc != null && sc.charInfo != null) return sc.charInfo;
            return MakerChaCtrl();
        }

        internal static ChaFileAccessory.PartsInfo[] GetCurrentParts(ChaControl ctrl)
        {
            try
            {
                if (ctrl != null && ctrl.nowCoordinate != null && ctrl.nowCoordinate.accessory != null)
                    return ctrl.nowCoordinate.accessory.parts;
            }
            catch { }
            return null;
        }

        /// <summary>尝试通过 ChaListControl 解析饰品的真实可读名称，失败回退 type/id + parentKey。</summary>
        internal static string GetAccessoryDisplayName(ChaControl ctrl, ChaFileAccessory.PartsInfo p)
        {
            if (AccessoryMerger.IsEmptyAccessory(p)) return "空 / Empty";
            string fallback = p.type + "/" + p.id + (string.IsNullOrEmpty(p.parentKey) ? "" : " " + p.parentKey);
            try
            {
                if (ctrl != null && ctrl.lstCtrl != null)
                {
                    ChaListDefine.CategoryNo cat = (ChaListDefine.CategoryNo)p.type;
                    ListInfoBase info = ctrl.lstCtrl.GetListInfo(cat, p.id);
                    if (info != null && !string.IsNullOrEmpty(info.Name))
                        return info.Name + (string.IsNullOrEmpty(p.parentKey) ? "" : " [" + p.parentKey + "]");
                }
            }
            catch { }
            return fallback;
        }

        /// <summary>获取指定槽位（含 MoreAccessories 20+ 扩展槽）的饰品根 GameObject，用于悬停 3D 线框轮廓定位。</summary>
        internal static GameObject GetAccessoryGameObject(ChaControl ctrl, int slot)
        {
            if (ctrl == null || slot < 0) return null;
            try
            {
                if (!_accApiResolved)
                {
                    _accApiResolved = true;
                    Type apiType = FindLoadedType("KKAPI.Maker.AccessoriesApi");
                    if (apiType != null)
                    {
                        _getAccObjMethod = apiType.GetMethod("GetAccessoryObject",
                            BindingFlags.Public | BindingFlags.Static, null,
                            new Type[] { typeof(ChaControl), typeof(int) }, null);
                    }
                }
                if (_getAccObjMethod != null)
                {
                    GameObject go = _getAccObjMethod.Invoke(null, new object[] { ctrl, slot }) as GameObject;
                    if (go != null) return go;
                }
            }
            catch { }

            try
            {
                if (ctrl.objAccessory != null && slot < ctrl.objAccessory.Length)
                    return ctrl.objAccessory[slot];
            }
            catch { }
            return null;
        }
    }
}
