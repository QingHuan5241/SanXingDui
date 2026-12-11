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

        [Header("音效")]
        public AudioSource audioSource;

        [Tooltip("刷土音。可以放多个，播放时随机选一个")]
        public AudioClip[] brushClips;

        [Tooltip("两次刷土音的最小间隔（秒）。太小会糊成一片")]
        public float minSoundInterval = 0.12f;

        [Header("调试")]
        public bool drawDebug = false;

        [Header("跟随手柄射线")]
        [Tooltip("开启后刷头沿手柄指向摆放，跟着手柄一起转。\n" +
                 "关闭时刷头固定在控制器本地坐标的 brushOffset 位置（老行为，看起来总是朝下）。")]
        public bool followControllerRay = true;

        [Tooltip("刷头沿手柄射线伸出多远（米）")]
        public float rayDistance = 0.55f;

        [Tooltip("刷头相对手柄指向的俯仰角（度）。负值让刷毛朝下")]
        public float rayPitch = -30f;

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

        /// <summary>
        /// 把整支刷子沿手柄指向摆放。
        ///
        /// 刷头是球形作用范围，本来没有「朝向」判定，
        /// 这里只调整摆放姿态，让它出现在玩家指的方向上，而不是固定挂在手下方。
        ///
        /// 和铲子一样，刷子也当成一个整体来搬：
        /// brushAnchor 是整支刷子的根（Handle 和 Bristle 都是它的子物体），
        /// 只动它一个，内部的杆和刷毛相对关系天然保持不变。
        /// </summary>
        void FollowControllerRay()
        {
            if (!followControllerRay) return;
            var vis = brushAnchor;
            if (vis == null || vis.parent == null) return;

            if (!_originCaptured)
            {
                _originPos = vis.localPosition;
                _originRot = vis.localRotation;
                // 原姿态下整支刷子朝哪：brushAnchor 在 (0,0,0)，
                // 真正的刷毛在子物体里更深的位置，直接用子物体里最远的那个来定方向。
                _originDir = Vector3.down;
                float best = 0f;
                for (int i = 0; i < vis.childCount; i++)
                {
                    var c = vis.GetChild(i);
                    float d = c.localPosition.magnitude;
                    if (d > best) { best = d; _originDir = c.localPosition.normalized; }
                }
                _originCaptured = true;
            }

            // 把原始指向转到手柄 forward，再按 rayPitch 压一下
            Quaternion toRay = Quaternion.FromToRotation(_originDir, transform.forward);
            toRay *= Quaternion.AngleAxis(rayPitch, Vector3.right);

            Vector3 push = transform.forward * Mathf.Max(0.05f, rayDistance);

            vis.localPosition = toRay * _originPos + push;
            vis.localRotation = toRay * _originRot;
        }

        Vector3 _originPos;
        Quaternion _originRot;
        Vector3 _originDir = Vector3.down;
        bool _originCaptured;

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

        // 还原刷子的原始姿态。
        // 跟随射线会改 brushAnchor 的 localPosition，
        // 不还原的话退出 Play 时这个值会被写回场景，原始姿态就丢了。
        // 只在真正退出运行时做，不能放 OnDisable —— 切工具会 enabled=false，
        // 那样每切一次刷子就跳回原位。
        void OnApplicationQuit() { RestoreBrushPose(); }
        void OnDestroy() { RestoreBrushPose(); }

        void RestoreBrushPose()
        {
            if (!_originCaptured || brushAnchor == null) return;
            brushAnchor.localPosition = _originPos;
            brushAnchor.localRotation = _originRot;
        }

        void Update()
        {
            // 先摆刷头，再取位置，否则这一帧用的是上一帧的位置
            FollowControllerRay();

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

            PlayBrushSound(c);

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

        /// <summary>
        /// 刷土音。
        ///
        /// 按最小间隔播放：刷动是连续的，每帧都响会糊成噪音。
        /// 音调和音量带一点随机，避免听起来像循环播放。
        /// </summary>
        void PlayBrushSound(Vector3 point)
        {
            if (audioSource == null || brushClips == null || brushClips.Length == 0) return;
            if (Time.time - _lastBrushSoundTime < minSoundInterval) return;

            _lastBrushSoundTime = Time.time;

            audioSource.transform.position = point;
            audioSource.pitch = Random.Range(0.92f, 1.08f);
            audioSource.PlayOneShot(brushClips[Random.Range(0, brushClips.Length)],
                                    Random.Range(0.5f, 0.75f));
        }

        float _lastBrushSoundTime = -99f;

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
