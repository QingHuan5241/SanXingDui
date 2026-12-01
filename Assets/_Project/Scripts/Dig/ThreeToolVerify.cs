using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 三把工具分工回归测试（手动运行）。
    ///
    /// 现在的设计
    ///   保护土只是颜色不同的土，铲子和手铲都能铲，铲到时仍弹「发现文物」。
    ///   真正只归刷子的是浮土（Artifact/Overburden 那层）。
    ///
    /// 期望
    ///   ① 铲子铲保护土   > 0，并上报文物
    ///   ② 手铲铲保护土   > 0
    ///   ③ 手铲覆盖面积   约为铲子的 1/4
    ///   ④ 两把铲子都不碰浮土（Overburden 保持可见）
    ///   ⑤ 切换           铲子 -> 手铲 -> 刷子 -> 铲子
    ///
    /// 用法：挂到场景里任意空物体，进 Play 看 Console。平时不要挂。
    /// </summary>
    public class ThreeToolVerify : MonoBehaviour
    {
        void Start() { StartCoroutine(Run()); }

        IEnumerator Run()
        {
            var soil = FindObjectOfType<SoilLayer>();
            var arts = ArtifactRegistry.All;
            var right = GameObject.Find("XR Origin (XR Rig)/Camera Offset/Right Controller");
            if (soil == null || arts.Count == 0 || right == null) { Debug.LogError("[TT] missing"); yield break; }

            var sw = right.GetComponent<ToolSwitcher>();
            var a = arts[0];
            Vector3 c = new Vector3(a.transform.position.x, 0f, a.transform.position.z);

            Debug.Log($"[TT] 保护土格={soil.LooseCount} 该点IsLoose={soil.IsLooseAt(c)}");

            // 铲面尺寸对比
            if (sw.shovel != null && sw.handShovel != null)
            {
                Vector2 big = sw.shovel.EffectiveFootprintSize;
                Vector2 small = sw.handShovel.EffectiveFootprintSize;
                float ratio = (small.x * small.y) / Mathf.Max(0.0001f, big.x * big.y);
                Debug.Log($"[TT] 铲面 铲子={big.x:F3}x{big.y:F3} 手铲={small.x:F3}x{small.y:F3} " +
                          $"面积比={ratio:F2} 期望约0.25 {(ratio > 0.15f && ratio < 0.4f ? "通过" : "失败")}");
            }

            var size = new Vector2(0.30f, 0.26f);

            float s1 = soil.ScoopArea(c, size, 0f, -0.35f);
            Debug.Log($"[TT] ①铲子铲保护土 {s1 * 1e6f:F0}cm3 期望>0 {(s1 > 0f ? "通过" : "失败")} " +
                      $"上报文物={(soil.LastScoopArtifact != null ? soil.LastScoopArtifact.displayName : "null")}");

            float s2 = soil.ScoopArea(c, size, 0f, -0.35f);
            Debug.Log($"[TT] ②继续铲 {s2 * 1e6f:F0}cm3 保护土格={soil.LooseCount}");

            Debug.Log($"[TT] ④浮土还在={(a.OverburdenCleared == false)} " +
                      $"期望True {(a.OverburdenCleared == false ? "通过" : "失败")}");

            yield return null;
            for (int k = 0; k < 3; k++)
            {
                sw.Next();
                yield return null;
                var hv = right.transform.Find("HandShovelVisual");
                Debug.Log($"[TT] 切换 current={sw.current} " +
                          $"铲子={sw.shovel.enabled} " +
                          $"手铲={(sw.handShovel != null && sw.handShovel.enabled)} " +
                          $"刷子={sw.brush.enabled} " +
                          $"手铲模型={(hv != null && hv.gameObject.activeSelf)}");
            }

            Debug.Log("[TT] 结束");
        }
    }
}
