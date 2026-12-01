using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 完整挖掘流程回归测试（手动运行）。
    ///
    /// 流程
    ///   1. 铲子挖普通土，挖到文物上方被保护土挡住
    ///   2. 手铲铲掉保护土（只铲这一种土）
    ///   3. 保护土铲完后，器物上仍盖着浮土
    ///   4. 刷子刷掉浮土 -> 弹「已清理」
    ///
    /// 期望
    ///   ① 铲子铲保护土        0 cm3
    ///   ② 手铲浅铲           > 0，且保护土标记保留（没削到器物表面就不算铲完）
    ///   ③ 手铲铲到底         保护土标记消失，但浮土还在
    ///   ④ 刷子刷完           浮土已清 = True
    ///   ⑤ 切换              铲子 -> 手铲 -> 刷子 -> 铲子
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

            bool tpdWas = tpd != null && tpd.enabled;
            if (tpd != null) tpd.enabled = false;

            var size = new Vector2(0.30f, 0.26f);

            // ① 铲子铲保护土 -> 0
            float s1 = soil.ScoopArea(c, size, 0f, -0.40f);
            Debug.Log($"[FV] ①铲子铲保护土 {s1 * 1e6f:F0}cm3 期望0 {(s1 <= 0f ? "通过" : "失败")}");

            // ② 手铲浅铲（铲刃悬在器物上方）-> 保护土标记必须保留
            float shallow = a.TopY + 0.02f;
            float s2 = soil.ScoopLooseArea(c, size, 0f, shallow);
            Debug.Log($"[FV] ②手铲浅铲 {s2 * 1e6f:F0}cm3 期望>0 {(s2 > 0f ? "通过" : "失败")} " +
                      $"仍在保护土={soil.IsLooseAt(c)} 期望True {(soil.IsLooseAt(c) ? "通过" : "失败")}");

            // ③ 手铲一直铲到器物表面
            for (int k = 0; k < 30; k++)
                soil.ScoopLooseArea(c, size, 0f, -0.40f);

            Debug.Log($"[FV] ③手铲铲到底 保护土格={soil.LooseCount} 该点IsLoose={soil.IsLooseAt(c)} " +
                      $"土面={soil.GetHeightAt(c):F4} 器物顶={a.TopY:F4}");
            Debug.Log($"[FV] ③浮土还在={(a.OverburdenCleared == false)} 期望True {(a.OverburdenCleared == false ? "通过" : "失败")}");

            // ④ 刷子刷 -> 浮土被清掉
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

            Debug.Log($"[FV] ④刷子刷完 浮土已清={a.OverburdenCleared} 期望True {(a.OverburdenCleared ? "通过" : "失败")}");

            // ⑤ 切换循环
            sw.SetTool(ToolSwitcher.Tool.Shovel);
            yield return null;
            for (int k = 0; k < 3; k++)
            {
                sw.Next();
                yield return null;
                var hv = right.transform.Find("HandShovelVisual");
                Debug.Log($"[FV] ⑤切换 current={sw.current} 铲子={sw.shovel.enabled} " +
                          $"手铲={(sw.handShovel != null && sw.handShovel.enabled)} 刷子={sw.brush.enabled} " +
                          $"手铲模型={(hv != null && hv.gameObject.activeSelf)}");
            }

            if (tpd != null) tpd.enabled = tpdWas;
            Debug.Log("[FV] 结束");
        }
    }
}
