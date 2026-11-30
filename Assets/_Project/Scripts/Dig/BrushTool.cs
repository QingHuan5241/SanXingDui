using UnityEngine;
using UnityEngine.InputSystem.XR;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：削掉覆盖在文物上的浮土。
    ///
    /// 设计（和铲子同一套逻辑）
    ///   刷头是一个圆形区域，每帧扫过哪里就把那里的浮土削掉一层。
    ///   刷头自身的 transform（brushAnchor）同时决定位置、大小和朝向 ——
    ///   和 ShovelBlade 用 ShovelHead 做锚点是同一个思路。
    ///
    /// 和铲子的区别
    ///   铲子削「所有土」，刷子只削「标记为浮土的那部分土」。
    ///   所以刷子路过生土不会挖坑，只会带走浮土。
    ///
    /// 为什么不再用进度累积
    ///   进度方案需要预设「清多少次算干净」，一旦保护高度算不准就会卡住。
    ///   改成和铲子一样按区域削，刷到哪削到哪，削到文物表面自然停下，不会残留。
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头锚点（推荐）")]
        [Tooltip("把刷头模型拖进来。指定后作用范围跟随它的位置、大小和朝向。" +
                 "留空则用下面的 brushOffset / brushRadius")]
        public Transform brushAnchor;

        [Header("刷头（未指定锚点时生效）")]
        [Tooltip("刷头相对本物体的局部偏移")]
        public Vector3 brushOffset = new Vector3(0f, -0.155f, 0.135f);

        [Tooltip("刷头作用半径（米）")]
        public float brushRadius = 0.08f;

        [Header("削土")]
        [Tooltip("刷头每帧最多削掉多深（米）。小一点更细腻")]
        public float maxDepthPerFrame = 0.012f;

        [Tooltip("单次移动小于这个距离不判定（米）")]
        public float minMove = 0.001f;

        [Tooltip("刷头在浮土上方多少距离内算够得着（米）")]
        public float reachAbove = 0.12f;

        [Tooltip("刷头压到浮土下方多少距离内算够得着（米）")]
        public float reachBelow = 0.10f;

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        /// <summary>本帧是否刷到浮土。</summary>
        public bool LastFrameBrushed { get; private set; }

        /// <summary>本帧碰到的文物。</summary>
        public Artifact LastArtifact { get; private set; }

        /// <summary>本帧削掉浮土的体积。</summary>
        public float LastFrameVolume { get; private set; }

        public System.Action<Vector3, float> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        Vector3 _lastTip;
        bool _hasLast;

        /// <summary>刷头世界坐标。</summary>
        public Vector3 BrushWorldCenter
        {
            get { return brushAnchor != null ? brushAnchor.position : transform.TransformPoint(brushOffset); }
        }

        /// <summary>刷头实际半径（跟随锚点缩放）。</summary>
        public float EffectiveRadius
        {
            get
            {
                if (brushAnchor == null) return brushRadius;
                Vector3 s = brushAnchor.lossyScale;
                return Mathf.Max(0.005f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) * 0.5f);
            }
        }

        void Awake() { _hasLast = false; }

        void Update()
        {
            Vector3 tip = BrushWorldCenter;

            if (!_hasLast)
            {
                _lastTip = tip;
                _hasLast = true;
                return;
            }

            LastFrameBrushed = false;
            LastArtifact = null;
            LastFrameVolume = 0f;

            float move = (tip - _lastTip).magnitude;
            if (move >= minMove) Process(tip, move);

            _lastTip = tip;
        }

        void Process(Vector3 tip, float move)
        {
            var soil = FindSoil();
            if (soil == null) return;

            float radius = EffectiveRadius;
            Vector2 size = new Vector2(radius * 2f, radius * 2f);
            Vector3 c = new Vector3(tip.x, 0f, tip.z);

            // 高度门槛：刷头要够得着浮土表面
            float surface = soil.GetHeightAt(c);
            float dy = tip.y - surface;
            if (dy > reachAbove || dy < -reachBelow) return;

            // 1) 先检查这里是不是浮土
            if (!soil.IsLooseAt(c)) return;

            // 2) 削一层浮土。削到多深由刷头压下去多少决定，
            //    再限制单帧最大量，和铲子的逻辑一致。
            float sink = -dy;                           // 压入浮土为正
            float cutDepth = Mathf.Clamp(sink, 0.001f, maxDepthPerFrame);
            float floorY = surface - cutDepth;

            float removed = soil.BrushLooseSoil(c, size, 0f, floorY, maxDepthPerFrame);
            if (removed <= 0f) return;

            LastFrameBrushed = true;
            LastFrameVolume = removed;
            LastArtifact = ArtifactRegistry.FindAt(c);

            OnBrushed?.Invoke(c, removed);

            // 3) 都刷干净了就算完成
            if (LastArtifact != null && !LastArtifact.OverburdenCleared)
            {
                if (soil.LooseCount == 0 || AllLooseGone(soil, LastArtifact))
                {
                    LastArtifact.ClearOverburden();
                    OnArtifactCleared?.Invoke(LastArtifact);
                }
            }

            if (drawDebug)
            {
                Debug.DrawRay(tip, Vector3.up * 0.06f, Color.cyan);
                Debug.DrawLine(_lastTip, tip, Color.green);
            }
        }

        /// <summary>本件文物覆盖范围内是否已经没有浮土了。</summary>
        bool AllLooseGone(SoilLayer soil, Artifact a)
        {
            Vector3 c = a.transform.position;
            float r = Mathf.Max(a.transform.localScale.x, a.transform.localScale.z);
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.PI * 0.25f;
                Vector3 p = c + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 0.05f;
                if (soil.IsLooseAt(p)) return false;
            }
            return true;
        }

        SoilLayer FindSoil()
        {
            if (_soil == null) _soil = GetComponentInParent<SoilLayer>();
            if (_soil == null) _soil = FindObjectOfType<SoilLayer>();
            return _soil;
        }

        SoilLayer _soil;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.85f);
            Gizmos.DrawWireSphere(BrushWorldCenter, EffectiveRadius);
        }
    }
}
