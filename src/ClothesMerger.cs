using System.Collections;
using UnityEngine;

namespace StudioPartialLoad
{
    /// <summary>Studio 与 Maker 共享的服装部位合并器（修复 subPartsId / hideBraOpt / hideShortsOpt / shoesType 索引映射 Bug）。</summary>
    internal static class ClothesMerger
    {
        internal static void MergeClothes(
            ChaFileClothes dst,
            ChaFileClothes srcBefore,
            bool keepAllClothes,
            bool[] loadKinds,
            ChaControl ctrl,
            byte beforeShoes)
        {
            if (dst == null || srcBefore == null) return;

            bool keepTop = keepAllClothes || (loadKinds != null && loadKinds.Length > 0 && !loadKinds[0]);
            bool keepBot = keepAllClothes || (loadKinds != null && loadKinds.Length > 1 && !loadKinds[1]);
            bool keepShoesInner = keepAllClothes || (loadKinds != null && loadKinds.Length > 7 && !loadKinds[7]);
            bool keepShoesOuter = keepAllClothes || (loadKinds != null && loadKinds.Length > 8 && !loadKinds[8]);

            if (dst.parts != null && srcBefore.parts != null)
            {
                int maxParts = dst.parts.Length < srcBefore.parts.Length ? dst.parts.Length : srcBefore.parts.Length;
                for (int i = 0; i < 9 && i < maxParts; i++)
                {
                    bool keepThis = keepAllClothes || (loadKinds != null && i < loadKinds.Length && !loadKinds[i]);
                    if (keepThis)
                        dst.parts[i] = srcBefore.parts[i];
                }
            }

            // P0 #1 修复：subPartsId[0..2]（水手服领/夹克内搭/饰带）与 hideBraOpt[0..1] 均隶属上衣 (kind 0)，绝不按 ClothesKind i 索引！
            if (keepTop)
            {
                if (dst.subPartsId != null && srcBefore.subPartsId != null)
                {
                    int n = dst.subPartsId.Length < srcBefore.subPartsId.Length ? dst.subPartsId.Length : srcBefore.subPartsId.Length;
                    for (int s = 0; s < n; s++) dst.subPartsId[s] = srcBefore.subPartsId[s];
                }
                if (dst.hideBraOpt != null && srcBefore.hideBraOpt != null)
                {
                    int n = dst.hideBraOpt.Length < srcBefore.hideBraOpt.Length ? dst.hideBraOpt.Length : srcBefore.hideBraOpt.Length;
                    for (int h = 0; h < n; h++) dst.hideBraOpt[h] = srcBefore.hideBraOpt[h];
                }
            }

            // hideShortsOpt[0..1] 隶属上衣/下装的防穿模遮罩
            if (keepTop || keepBot)
            {
                if (dst.hideShortsOpt != null && srcBefore.hideShortsOpt != null)
                {
                    int n = dst.hideShortsOpt.Length < srcBefore.hideShortsOpt.Length ? dst.hideShortsOpt.Length : srcBefore.hideShortsOpt.Length;
                    for (int h = 0; h < n; h++) dst.hideShortsOpt[h] = srcBefore.hideShortsOpt[h];
                }
            }

            // P0 #10 修复：keepAllClothes 或任一鞋部位保留时均恢复 shoesType
            if ((keepShoesInner || keepShoesOuter) && ctrl != null && ctrl.fileStatus != null)
                ctrl.fileStatus.shoesType = beforeShoes;
        }

        /// <summary>两帧后检查全部 9 个服装部位（含室内/室外鞋）是否被异步协程覆盖失活，必要时补一次无副作用 Reload。</summary>
        internal static IEnumerator EnsureClothesVisible(ChaControl ctrl)
        {
            yield return null;
            yield return null;
            if (ctrl == null || ctrl.nowCoordinate == null || ctrl.nowCoordinate.clothes == null) yield break;
            ChaFileClothes cl = ctrl.nowCoordinate.clothes;
            GameObject[] objs = null;
            try { objs = ctrl.objClothes; } catch { }
            byte[] states = null;
            byte shoesType = 0;
            try
            {
                if (ctrl.fileStatus != null)
                {
                    states = ctrl.fileStatus.clothesState;
                    shoesType = ctrl.fileStatus.shoesType;
                }
            }
            catch { }
            int count = cl.parts != null ? cl.parts.Length : 0;
            for (int k = 0; k < 9 && k < count; k++)
            {
                if (k == 7 && shoesType == 1) continue;
                if (k == 8 && shoesType == 0) continue;
                if (cl.parts[k] == null || cl.parts[k].id == 0) continue;
                if (states != null && k < states.Length && states[k] != 0) continue;
                GameObject go = (objs != null && k < objs.Length) ? objs[k] : null;
                if (go == null || !go.activeSelf)
                {
                    Plugin.Log.LogWarning("clothes kind " + k + " missing after load (id=" + cl.parts[k].id + "), retry reload.");
                    ctrl.Reload(false, true, true, true);
                    yield break;
                }
            }
        }
    }
}
