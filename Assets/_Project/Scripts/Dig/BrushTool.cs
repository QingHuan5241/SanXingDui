using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：刷文物上的浮土。
    ///
    /// 手感：需要来回刷几下才清干净
    ///   刷头压在文物上、并且**有位移**时才累积进度。
    ///   站着不动不涨，必须来回蹭。
    ///   进度满了才把浮土清除掉（隐藏浮土模型 + 土面落到器物表面）。
    ///
    /// 渐进反馈
    ///   进度越大，浮土模型往下沉一点、颜色变浅一点，
    ///   玩家能看出「快刷完了」，而不是干等着突然消失。
    ///
    /// 和铲子的关系
    ///   普通土 / 保护土：铲子和手铲都能挖
    ///   浮土：只有刷子能处理
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头锚点")]
        [Tooltip("刷头模型。作用范围的位置和大小都跟随它")]
        public Transform brushAnchor;

        [Header("兜底（未指定锚点时生效）")]
        public Vector3 brushOffset = new Vector3(0f, -1.206f, 0.323f);

        [Tooltip("刷头作用半径（米）")]
        public float brushRadius = 0.13f;

        [Header("刷土进度")]
        [Tooltip("每移动 1 米累积多少进度。1.2 表示刷约 0.85 米清完一件")]
        public float cleanRatePerMeter = 1.2f;

        [Tooltip("单帧位移小于这个值不算在刷（米），防止手抖或站着不动")]
        public float minMove = 0.001f;

        [Tooltip("单帧位移超过这个值视为瞬移（切工具/传送），不计进度（米）")]
        public float jumpThreshold = 0.12f;

        [Tooltip("离开文物多久后进度清零（秒）。短暂移开不会前功尽弃")]
        public float resetDelay = 0.6f;

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        /// <summary>本帧是否在刷（有位移且压在文物上）。</summary>
        public bool LastFrameBrushed { get; private set; }

        /// <summary>当前文物的清理进度 0~1。</summary>
        public float Progress => _progress;

        /// <summary>当前正在刷的文物。</summary>
        public Artifact LastArtifact { get; private set; }

        public System.Action<Vector3, float> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        SoilLayer _soil;
        Vector3 _lastHead;
        bool _hasLast;

        Artifact _target;
        float _progress;
        float _leaveTimer;

        /// <summary>刷头中心的世界坐标。</summary>
        public Vector3 BrushWorldCenter =>
            brushAnchor != null ? brushAnchor.position : transform.TransformPoint(brushOffset);

        /// <summary>刷头作用半径（跟随锚点缩放）。</summary>
        public float EffectiveRadius
        {
            get
            {
                if (brushAnchor == null) return Mathf.Max(0.01f, brushRadius);
                Vector3 s = brushAnchor.lossyScale;
                return Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) * 0.5f);
            }
        }

        void OnEnable()
        {
            // 必须重置上一帧位置。
            // 否则「上次离开时的刷头位置」和「这次启用后的位置」之间那段距离
            // 会被当成一次巨大的刷动，进度瞬间填满，一下就刷完了。
            _hasLast = false;
            ResetProgress();
        }

        void OnDisable()
        {
            // 换工具时把没刷完的进度丢掉，避免下次切回来凭空完成
            ResetProgress();
            _hasLast = false;
        }

        void Update()
        {
            LastFrameBrushed = false;
            LastArtifact = null;

            var soil = FindSoil();
            if (soil == null) return;

            Vector3 head = BrushWorldCenter;
            Vector3 c = new Vector3(head.x, 0f, head.z);

            // 刷头这一帧的位移
            float move = 0f;
            if (_hasLast) move = (head - _lastHead).magnitude;
            _lastHead = head;
            _hasLast = true;

            // 找刷头下面的文物
            var art = ArtifactRegistry.FindAt(c);

            if (art == null || art.OverburdenCleared)
            {
                // 不在刷东西：过一小会儿再清进度，短暂移开不打断
                _leaveTimer += Time.deltaTime;
                if (_leaveTimer >= resetDelay) ResetProgress();
                return;
            }

            _leaveTimer = 0f;

            // 换了一件文物，进度重来
            if (_target != art) ResetProgress();
            _target = art;
            LastArtifact = art;

            // 必须有实际位移才算在刷
            if (move < minMove) return;

            // 单帧位移过大 = 瞬移（切工具、传送、刚摆位），不能算进进度，
            // 否则一下就刷完了，玩家根本没来回刷。
            if (move > jumpThreshold) return;

            LastFrameBrushed = true;

            _progress += move * cleanRatePerMeter;

            // 浮土模型随进度逐渐下沉、变浅，给出「快刷完了」的反馈
            art.SetOverburdenProgress(Mathf.Clamp01(_progress));

            OnBrushed?.Invoke(c, _progress);

            if (_progress >= 1f)
            {
                _progress = 1f;
                ClearArtifact(soil, art);
            }

            if (drawDebug) Debug.DrawRay(c, Vector3.up * 0.3f, Color.cyan);
        }

        void ClearArtifact(SoilLayer soil, Artifact art)
        {
            // 把这一片的土落到器物表面，避免浮土去掉后还剩一层
            soil.ClearLooseAt(new Vector3(art.transform.position.x, 0f, art.transform.position.z),
                              Mathf.Max(art.FootprintSize.x, art.FootprintSize.y) * 0.5f);

            art.ClearOverburden();
            OnArtifactCleared?.Invoke(art);

            ResetProgress();
        }

        void ResetProgress()
        {
            // 先把没刷完的浮土模型恢复原样，再丢掉引用
            if (_target != null && !_target.OverburdenCleared)
                _target.SetOverburdenProgress(0f);

            _progress = 0f;
            _target = null;
        }

        SoilLayer FindSoil()
        {
            if (_soil == null) _soil = GetComponentInParent<SoilLayer>();
            if (_soil == null) _soil = FindObjectOfType<SoilLayer>();
            return _soil;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.85f);
            Gizmos.DrawWireSphere(BrushWorldCenter, EffectiveRadius);
        }
    }
}
