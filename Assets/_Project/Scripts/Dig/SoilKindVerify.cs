using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 两种土的归属回归测试（手动运行）。
    ///
    /// 设计约定
    ///   浮土是「另一种土」，不是普通土上的一个标记：
    ///     铲子 ScoopArea      只动普通土，碰到浮土格直接跳过
    ///     刷子 BrushLooseSoil 只动浮土
    ///   两边切削机制完全一样（区域矩形、单帧限深、探方边界），
    ///   区别只在「各自认哪种土」。
    ///   副作用正好是想要的效果：铲到文物上方会被浮土挡住，玩家只能换刷子。
    ///
    /// 怎么用
    ///   把本组件挂到场景里任意空物体，进 Play，看 Console：
    ///     ① 铲子铲浮土   -> 应为 0
    ///     ② 刷子刷浮土   -> 应 > 0
    ///     ③ 刷子刷普通土 -> 应为 0
    ///     ④ 铲子铲普通土 -> 应 > 0
    ///   平时不要挂在场景里。
    /// </summary>
    public class SoilKindVerify : MonoBehaviour
    {
        void Start() { StartCoroutine(Run()); }

        IEnumerator Run()
        {
            var soil = FindObjectOfType<SoilLayer>();
            var arts = ArtifactRegistry.All;
            if (soil == null || arts.Count == 0) { Debug.LogError("[SK] missing"); yield break; }

            var a = arts[0];
            Vector3 loosePt = new Vector3(a.transform.position.x, 0f, a.transform.position.z);
            Vector3 soilPt = new Vector3(loosePt.x - 1.0f, 0f, loosePt.z);
            var size = new Vector2(0.20f, 0.20f);

            Debug.Log($"[SK] 浮土点={loosePt} IsLoose={soil.IsLooseAt(loosePt)}");
            Debug.Log($"[SK] 普通土点={soilPt} IsLoose={soil.IsLooseAt(soilPt)}");

            float s1 = soil.ScoopArea(loosePt, size, 0f, -0.30f);
            float b1 = soil.BrushLooseSoil(loosePt, size, 0f, -0.30f, 0.05f);
            float b2 = soil.BrushLooseSoil(soilPt, size, 0f, -0.30f, 0.05f);
            float s2 = soil.ScoopArea(soilPt, size, 0f, -0.30f);

            Debug.Log($"[SK] ①铲子铲浮土   removed={s1 * 1e6f:F0}cm3 期望0    {(s1 <= 0f ? "通过" : "失败")}");
            Debug.Log($"[SK] ②刷子刷浮土   removed={b1 * 1e6f:F0}cm3 期望>0  {(b1 > 0f ? "通过" : "失败")}");
            Debug.Log($"[SK] ③刷子刷普通土 removed={b2 * 1e6f:F0}cm3 期望0    {(b2 <= 0f ? "通过" : "失败")}");
            Debug.Log($"[SK] ④铲子铲普通土 removed={s2 * 1e6f:F0}cm3 期望>0  {(s2 > 0f ? "通过" : "失败")}");
            Debug.Log($"[SK] 总结: 铲子只铲土={(s1 <= 0f && s2 > 0f)} 刷子只刷浮土={(b1 > 0f && b2 <= 0f)}");
            Debug.Log("[SK] 结束");

            yield return null;
        }
    }
}
