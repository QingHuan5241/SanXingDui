using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子 / 铲子分工回归测试（手动运行）。
    ///
    /// 约定
    ///   浮土是「另一种土」：
    ///     铲子 ScoopArea  只动普通土，遇到浮土格跳过，并上报「这里有文物」
    ///     刷子            碰到浮土直接清除
    ///   所以先用铲子挖，挖到文物上方会被浮土挡住并弹出「发现文物」提示；
    ///   换刷子刷掉浮土，弹「已清理」；之后铲子可以继续正常挖。
    ///
    /// 期望结果
    ///   ① 铲子铲浮土   -> 被挡=True，土面不变
    ///   ② 刷子扫一遍   -> 浮土减少，中心土面贴到器物表面，已清=True
    ///   ③ 清完再铲     -> 能正常挖
    ///
    /// 用法：挂到场景里任意空物体，进 Play 看 Console。平时不要挂。
    /// </summary>
    public class SimpleBrushVerify : MonoBehaviour
    {
        void Start() { StartCoroutine(Run()); }

        IEnumerator Run()
        {
            var soil = FindObjectOfType<SoilLayer>();
            var arts = ArtifactRegistry.All;
            var right = GameObject.Find("XR Origin (XR Rig)/Camera Offset/Right Controller");
            if (soil == null || arts.Count == 0 || right == null) { Debug.LogError("[SB] missing"); yield break; }

            var brush = right.GetComponent<BrushTool>();
            var sw = right.GetComponent<ToolSwitcher>();
            var tpd = right.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var a = arts[0];
            Vector3 c0 = new Vector3(a.transform.position.x, 0f, a.transform.position.z);

            Debug.Log($"[SB] 文物={a.displayName} 浮土格={soil.LooseCount} 范围={a.FootprintSize}");

            bool tpdWas = tpd != null && tpd.enabled;
            if (tpd != null) tpd.enabled = false;

            // ① 铲子铲浮土：应被挡住并上报文物
            soil.ScoopArea(c0, new Vector2(0.30f, 0.26f), 0f, -0.30f);
            Debug.Log($"[SB] ①铲子铲浮土: 被挡={soil.LastScoopBlockedByArtifact} " +
                      $"文物={(soil.LastScoopArtifact != null ? soil.LastScoopArtifact.displayName : "null")} " +
                      $"土面={soil.GetHeightAt(c0):F4}");

            // ② 刷子碰到浮土直接清
            if (sw != null) sw.SetTool(ToolSwitcher.Tool.Brush);
            yield return null;

            int before = soil.LooseCount;
            Vector3 local = right.transform.InverseTransformPoint(brush.BrushWorldCenter);
            int cleared = 0;

            for (int ix = -3; ix <= 3; ix++)
            for (int iz = -3; iz <= 3; iz++)
            {
                Vector3 gp = new Vector3(c0.x + ix * 0.05f, 0f, c0.z + iz * 0.05f);
                right.transform.position = new Vector3(gp.x, 0f, gp.z) - right.transform.rotation * local;
                Physics.SyncTransforms();
                yield return null;
                cleared += brush.LastFrameCleared;
            }

            Debug.Log($"[SB] ②刷子扫过: 累计清掉={cleared} 浮土 {before} -> {soil.LooseCount}");
            Debug.Log($"[SB] ②中心土面={soil.GetHeightAt(c0):F4} 已清={a.OverburdenCleared}");

            // ③ 清完再铲：应能正常挖
            float after = soil.ScoopArea(c0, new Vector2(0.30f, 0.26f), 0f, -0.40f);
            Debug.Log($"[SB] ③清完后铲子: removed={after * 1e6f:F0}cm3 土面={soil.GetHeightAt(c0):F4}");

            Debug.Log($"[SB] 结论：刷子直接清={(cleared > 0 && soil.LooseCount < before)}");
            Debug.Log($"[SB] 结论：清完能铲={(after > 0f)}");

            if (tpd != null) tpd.enabled = tpdWas;
            Debug.Log("[SB] 结束");
        }
    }
}
