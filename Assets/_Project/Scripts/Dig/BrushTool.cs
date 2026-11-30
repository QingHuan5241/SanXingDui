using System.Collections.Generic;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：清理文物表面的浮土。
    ///
    /// 为什么需要单独的工具
    ///   文物保护把土层钳在浮土表面，大铲子挖到这里就再也挖不动了。
    ///   真实的考古流程是：发现器物 → 换小工具 → 慢慢清浮土 → 露出器物。
    ///   这一步不能靠大铲子完成，必须换工具。
    ///
    /// 工作机制
    ///   刷子扫过文物 XZ 覆盖范围时，按「移动距离 × 覆盖比例」累积清理进度，
    ///   进度到 1 就调 Artifact.ClearOverburden()，浮土消失、保护高度下降。
    ///   不是一下子清完，要来回刷几下才有手感。
    ///
    /// 与铲子的关系
    ///   两者是并列的组件，同一时刻只启用一个（见 ToolSwitcher）。
    /// </summary>
    [ExecuteAlways]
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头")]
        [Tooltip("刷头相对本物体的局部偏移。一般放在刷毛尖端")]
        public Vector3 brushOffset = new Vector3(0f, -0.05f, 0.12f);

        [Tooltip("刷子作用半径（米）")]
        public float brushRadius = 0.08f;

        [Header("清理速度")]
        [Tooltip("每移动 1 米累积多少清理进度。1.0 表示刷 1 米就能清干净一件")]
        public float cleanRatePerMeter = 1.2f;

        [Tooltip("单次清扫的最小移动距离（米），滤掉手抖")]
        public float minMove = 0.003f;

        [Header("反馈")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        /// <summary>本帧是否在清理文物。</summary>
        public bool LastFrameBrushing { get; private set; }

        /// <summary>本帧清理的文物（没有则为 null）。</summary>
        public Artifact LastBrushedArtifact { get; private set; }

        /// <summary>本帧的清理进度增量。</summary>
        public float LastFrameProgress { get; private set; }

        /// <summary>正在清理的文物的当前进度 0~1。</summary>
        public float CurrentProgress { get; private set; }

        // 事件
        public System.Action<Artifact, float> OnBrushed;       // 参数：文物、进度增量
        public System.Action<Artifact> OnArtifactCleared;      // 浮土被清完

        // ---------- 运行时 ----------
        Vector3 _lastTip;
        bool _hasLast;
        readonly Dictionary<Artifact, float> _progress = new Dictionary<Artifact, float>();

        /// <summary>刷头世界坐标。</summary>
        public Vector3 BrushWorldCenter => transform.TransformPoint(brushOffset);

        void Awake()
        {
            _hasLast = false;
        }

        void Update()
        {
            Vector3 tip = BrushWorldCenter;

            if (!_hasLast)
            {
                _lastTip = tip;
                _hasLast = true;
                return;
            }

            LastFrameBrushing = false;
            LastBrushedArtifact = null;
            LastFrameProgress = 0f;

            float move = (tip - _lastTip).magnitude;
            if (move >= minMove) Process(tip, move);

            _lastTip = tip;
        }

        void Process(Vector3 tip, float move)
        {
            var arts = ArtifactRegistry.All;
            if (arts.Count == 0) return;

            Artifact best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < arts.Count; i++)
            {
                var a = arts[i];
                if (a == null || !a.isActiveAndEnabled) continue;
                if (a.Extracted || a.OverburdenCleared) continue;   // 已经清完的跳过

                // 刷头要落在文物覆盖范围（外扩一点，容错）
                if (!a.CoversXZ(tip)) continue;

                // 还要在高度上够得着：用该点对应的曲面高度判断
                float dy = tip.y - a.ProtectFloorYAt(tip);
                if (dy > 0.15f || dy < -0.12f) continue;

                float d = Vector3.Distance(new Vector3(tip.x, 0f, tip.z),
                                           new Vector3(a.transform.position.x, 0f, a.transform.position.z));
                if (d < bestDist) { bestDist = d; best = a; }
            }

            if (best == null) return;

            // 累积进度
            float delta = move * cleanRatePerMeter;
            _progress.TryGetValue(best, out float cur);
            cur = Mathf.Clamp01(cur + delta);
            _progress[best] = cur;

            LastFrameBrushing = true;
            LastBrushedArtifact = best;
            LastFrameProgress = delta;
            CurrentProgress = cur;

            OnBrushed?.Invoke(best, delta);

            if (cur >= 1f)
            {
                best.ClearOverburden();
                _progress.Remove(best);
                CurrentProgress = 0f;

                // 清完也给反馈：复用文物发现那套提示面板，避免玩家不知道刷成功了
                ArtifactFeedback.ShowClearedTip(best);

                OnArtifactCleared?.Invoke(best);
            }

            if (drawDebug)
                Debug.DrawRay(tip, Vector3.up * 0.08f, Color.yellow);
        }

        /// <summary>查询某件文物当前的清理进度（没刷过返回 0）。</summary>
        public float GetProgress(Artifact a)
        {
            if (a == null) return 0f;
            return _progress.TryGetValue(a, out float v) ? v : 0f;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireSphere(BrushWorldCenter, brushRadius);
        }
    }
}
