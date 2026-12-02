using System.Collections;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>临时：验证进度式刷子——要来回刷几下才清完。</summary>
    public class BrushProgressVerify : MonoBehaviour
    {
        void Start() { StartCoroutine(Run()); }

        IEnumerator Run()
        {
            var soil = FindObjectOfType<SoilLayer>();
            var arts = ArtifactRegistry.All;
            var right = GameObject.Find("XR Origin (XR Rig)/Camera Offset/Right Controller");
            if (soil == null || arts.Count == 0 || right == null) { Debug.LogError("[BP] missing"); yield break; }

            var sw = right.GetComponent<ToolSwitcher>();
            var brush = right.GetComponent<BrushTool>();
            var tpd = right.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var a = arts[0];
            Vector3 c = new Vector3(a.transform.position.x, 0f, a.transform.position.z);

            // 先把保护土削到器物表面（模拟玩家已经用铲子/手铲挖完）
            soil.ScoopArea(c, new Vector2(0.40f, 0.40f), 0f, -0.40f);

            bool tpdWas = tpd != null && tpd.enabled;
            if (tpd != null) tpd.enabled = false;
            if (sw != null) sw.SetTool(ToolSwitcher.Tool.Brush);
            yield return null;

            // 把刷头摆到文物上方
            Vector3 local = right.transform.InverseTransformPoint(brush.BrushWorldCenter);
            Vector3 baseCtrl = new Vector3(c.x, 0f, c.z) - right.transform.rotation * local;
            right.transform.position = baseCtrl;
            Physics.SyncTransforms();

            // ★ 关键：等几帧让 BrushTool 记录稳定后的刷头位置，
            //   否则「摆位」这一下的大位移会被当成一次刷动，进度瞬间满。
            for (int i = 0; i < 5; i++) yield return null;

            Debug.Log($"[BP] 准备完毕 保护土格={soil.LooseCount} 浮土已清={a.OverburdenCleared} " +
                      $"进度={brush.Progress:F2}");

            // ① 站着不动：进度不该涨
            float p0 = brush.Progress;
            for (int i = 0; i < 20; i++) yield return null;
            bool still = Mathf.Abs(brush.Progress - p0) < 0.001f;
            Debug.Log($"[BP] ①站着不动 进度 {p0:F3} -> {brush.Progress:F3} 期望不变 {(still ? "通过" : "失败")}");

            // ② 来回刷：进度逐渐涨，约 0.85m 位移后清完
            int frames = 0;
            float travelled = 0f;
            bool cleared = false;
            float prevP = brush.Progress;
            Vector3 prevPos = right.transform.position;

            while (frames < 900 && !cleared)
            {
                float s = Mathf.Sin(frames * 0.4f) * 0.05f;
                Vector3 pos = baseCtrl + right.transform.rotation * new Vector3(s, 0f, 0f);
                travelled += (pos - prevPos).magnitude;
                prevPos = pos;
                right.transform.position = pos;
                Physics.SyncTransforms();
                yield return null;
                frames++;

                if (frames % 40 == 0 && !cleared)
                    Debug.Log($"[BP]   帧{frames} 位移={travelled:F2}m 进度={brush.Progress:F2}");

                cleared = a.OverburdenCleared;
            }

            Debug.Log($"[BP] ②来回刷 {frames} 帧 累计位移={travelled:F2}m");
            Debug.Log($"[BP] ②浮土已清={a.OverburdenCleared}");
            Debug.Log($"[BP] ②结论 需要来回刷={(frames > 20)} 能刷完={cleared} " +
                      $"{(frames > 20 && cleared ? "通过" : "失败")}");

            if (tpd != null) tpd.enabled = tpdWas;
            Debug.Log("[BP] 结束");
        }
    }
}
