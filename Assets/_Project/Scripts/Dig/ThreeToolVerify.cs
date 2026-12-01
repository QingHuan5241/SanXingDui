using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 三把工具分工回归测试（手动运行）。
    ///
    /// 分工
    ///   铲子   ShovelBlade(targetSoil=Normal)  挖普通土，碰到保护土不动
    ///   手铲   ShovelBlade(targetSoil=Loose)   只铲保护土
    ///   刷子   BrushTool                        碰到浮土直接清除
    ///
    /// 期望
    ///   ① 铲子铲保护土   0
    ///   ② 手铲铲保护土   > 0
    ///   ③ 手铲铲普通土   0
    ///   ④ 铲子铲普通土   > 0
    ///   切换循环：铲子 -> 手铲 -> 刷子 -> 铲子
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
            Vector3 loosePt = new Vector3(a.transform.position.x, 0f, a.transform.position.z);
            Vector3 soilPt = new Vector3(loosePt.x - 1.0f, 0f, loosePt.z);

            Debug.Log($"[TT] 保护土点 IsLoose={soil.IsLooseAt(loosePt)}  普通土点 IsLoose={soil.IsLooseAt(soilPt)}");
            Debug.Log($"[TT] 保护土格数={soil.LooseCount}");

            var size = new Vector2(0.20f, 0.20f);

            float s1 = soil.ScoopArea(loosePt, size, 0f, -0.40f);
            Debug.Log($"[TT] ①铲子铲保护土   {s1 * 1e6f:F0}cm3 期望0   {(s1 <= 0f ? "通过" : "失败")}");

            float s2 = soil.ScoopLooseArea(loosePt, size, 0f, -0.40f);
            Debug.Log($"[TT] ②手铲铲保护土   {s2 * 1e6f:F0}cm3 期望>0 {(s2 > 0f ? "通过" : "失败")}");
            Debug.Log($"[TT]   铲完 IsLoose={soil.IsLooseAt(loosePt)} 保护土格={soil.LooseCount} 土面={soil.GetHeightAt(loosePt):F4}");

            float s3 = soil.ScoopLooseArea(soilPt, size, 0f, -0.40f);
            Debug.Log($"[TT] ③手铲铲普通土   {s3 * 1e6f:F0}cm3 期望0   {(s3 <= 0f ? "通过" : "失败")}");

            float s4 = soil.ScoopArea(soilPt, size, 0f, -0.40f);
            Debug.Log($"[TT] ④铲子铲普通土   {s4 * 1e6f:F0}cm3 期望>0 {(s4 > 0f ? "通过" : "失败")}");

            yield return null;
            for (int k = 0; k < 3; k++)
            {
                sw.Next();
                yield return null;
                var hv = right.transform.Find("HandShovelVisual");
                Debug.Log($"[TT] 切换 current={sw.current} " +
                          $"铲子={(sw.shovel != null && sw.shovel.enabled)} " +
                          $"手铲={(sw.handShovel != null && sw.handShovel.enabled)} " +
                          $"刷子={(sw.brush != null && sw.brush.enabled)} " +
                          $"手铲模型={(hv != null && hv.gameObject.activeSelf)}");
            }

            Debug.Log("[TT] 结束");
        }
    }
}
