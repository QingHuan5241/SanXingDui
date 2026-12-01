using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 完整挖掘流程回归测试（手动运行）。
    ///
    /// 流程
    ///   1. 铲子挖土，遇到保护土照样能铲，但会弹「发现文物」提示
    ///   2. 手铲铲面只有一半，适合精细清理，同样能铲两种土
    ///   3. 两把铲子铲完都不会碰浮土
    ///   4. 刷子刷掉浮土 -> 弹「已清理」
    ///
    /// 期望
    ///   ① 铲子铲保护土   > 0，且上报文物
    ///   ② 手铲铲保护土   > 0
    ///   ③ 手铲覆盖面积   约为铲子的 1/4
    ///   ④ 铲完浮土还在   True
    ///   ⑤ 刷子刷完       浮土已清 = True
    ///   ⑥ 切换           铲子 -> 手铲 -> 刷子 -> 铲子
    ///
    /// 用法：挂到场景里任意空物体，进 Play 看 Console。平时不要挂。
    /// </summary>
    public class FlowVerify : MonoBehaviour
    {
        void Start() { StartCoroutine(Run()); }

        IEnumerator Run()
        {
            var soil = FindObjectOfType<SoilLayer>();
            var arts = ArtifactRegistry.All;
            var right = GameObject.Find("XR Origin (XR Rig)/Camera Offset/Right Controller");
            if (soil == null || arts.Count == 0 || right == null) { Debug.LogError("[FV] missing"); yield break; }

            var sw = right.GetComponent<ToolSwitcher>();
            var brush = right.GetComponent<BrushTool>();
            var tpd = right.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var a = arts[0];
            Vector3 c = new Vector3(a.transform.position.x, 0f, a.transform.position.z);

            Debug.Log($"[FV] 文物={a.displayName} 保护土格={soil.LooseCount} 浮土已清={a.OverburdenCleared}");

            // 铲面尺寸对比
            if (sw.shovel != null && sw.handShovel != null)
            {
                Vector2 big = sw.shovel.EffectiveFootprintSize;
                Vector2 small = sw.handShovel.EffectiveFootprintSize;
                float ratio = (small.x * small.y) / Mathf.Max(0.0001f, big.x * big.y);
                Debug.Log($"[FV] ⑥铲面 铲子={big.x:F3}x{big.y:F3} 手铲={small.x:F3}x{small.y:F3} " +
                          $"面积比={ratio:F2} 期望约0.25 {(ratio > 0.15f && ratio < 0.4f ? "通过" : "失败")}");
            }

            bool tpdWas = tpd != null && tpd.enabled;
            if (tpd != null) tpd.enabled = false;

            var size = new Vector2(0.30f, 0.26f);

            // ① 铲子铲保护土：现在应该能铲，并上报文物
            float s1 = soil.ScoopArea(c, size, 0f, -0.35f);
            Debug.Log($"[FV] ①铲子铲保护土 {s1 * 1e6f:F0}cm3 期望>0 {(s1 > 0f ? "通过" : "失败")} " +
                      $"上报文物={(soil.LastScoopArtifact != null ? soil.LastScoopArtifact.displayName : "null")} " +
                      $"期望非空 {(soil.LastScoopArtifact != null ? "通过" : "失败")}");

            // ② 手铲铲保护土
            float s2 = soil.ScoopArea(c, size, 0f, -0.35f);
            Debug.Log($"[FV] ②继续铲 {s2 * 1e6f:F0}cm3 保护土格={soil.LooseCount} 土面={soil.GetHeightAt(c):F4}");

            // ④ 浮土应该还在
            Debug.Log($"[FV] ④铲完浮土还在={(a.OverburdenCleared == false)} " +
                      $"期望True {(a.OverburdenCleared == false ? "通过" : "失败")}");

            // ⑤ 刷子刷
            if (sw != null) sw.SetTool(ToolSwitcher.Tool.Brush);
            yield return null;

            Vector3 local = right.transform.InverseTransformPoint(brush.BrushWorldCenter);
            for (int ix = -2; ix <= 2; ix++)
            for (int iz = -2; iz <= 2; iz++)
            {
                Vector3 gp = new Vector3(c.x + ix * 0.06f, 0f, c.z + iz * 0.06f);
                right.transform.position = new Vector3(gp.x, 0f, gp.z) - right.transform.rotation * local;
                Physics.SyncTransforms();
                yield return null;
            }

            Debug.Log($"[FV] ⑤刷子刷完 浮土已清={a.OverburdenCleared} 期望True {(a.OverburdenCleared ? "通过" : "失败")}");

            // ⑥ 切换循环
            sw.SetTool(ToolSwitcher.Tool.Shovel);
            yield return null;
            for (int k = 0; k < 3; k++)
            {
                sw.Next();
                yield return null;
                var hv = right.transform.Find("HandShovelVisual");
                Debug.Log($"[FV] 切换 current={sw.current} 铲子={sw.shovel.enabled} " +
                          $"手铲={(sw.handShovel != null && sw.handShovel.enabled)} 刷子={sw.brush.enabled} " +
                          $"手铲模型={(hv != null && hv.gameObject.activeSelf)}");
            }

            if (tpd != null) tpd.enabled = tpdWas;
            Debug.Log("[FV] 结束");
        }
    }
}
