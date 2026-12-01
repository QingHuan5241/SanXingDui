using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：刷掉刷头下面的浮土。
    ///
    /// 作用点就是刷头本身
    ///   判定完全跟着 brushAnchor（BrushVisual/Bristle）走：
    ///   位置、覆盖尺寸、朝向都取它的。玩家看到刷头压在哪里，就刷哪里。
    ///
    /// 和铲子同一套逻辑
    ///   · 「刷头下沿」是绝对基准，下沿低于土面才削
    ///   · 单帧最多削 maxDepthPerFrame
    ///   · 有位移才处理（minMove）
    ///   · 取范围内最高土面，而不是中心点
    ///   · 检查探方边界
    /// 唯一的区别：落点方法换成 BrushLooseSoil（只削浮土格）。
    /// 方向判定去掉了 —— 刷子往哪个方向擦都能带走浮土。
    ///
    /// 刷头必须是接近水平的
    ///   刷头是斜的话，「下沿」会比中心低很多，
    ///   视觉上已经贴住土面了，判定却还没接触，于是「瞄了刷不掉」；
    ///   再挪一点角陷进去，又突然刷到 —— 这就是之前时灵时不灵的原因。
    ///   所以 BrushVisual/Bristle 的倾角要小（10° 左右）。
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头锚点")]
        [Tooltip("刷头模型。作用范围的位置、尺寸、朝向全部跟随它")]
        public Transform brushAnchor;

        [Header("兜底（未指定锚点时生效）")]
        public Vector3 brushOffset = new Vector3(0f, -1.206f, 0.323f);
        public Vector2 brushSize = new Vector2(0.30f, 0.26f);

        [Header("削土")]
        [Tooltip("单帧最多往下削多深（米）")]
        public float maxDepthPerFrame = 0.05f;

        [Tooltip("单次移动小于这个距离不处理（米）")]
        public float minMove = 0.002f;

        [Tooltip("不许刷到探方外")]
        public bool blockOutsideTrench = true;

        [Header("调试")]
        public bool drawDebug = false;
        public bool fileDebug = false;

        // ---------- 对外 ----------
        public bool LastFrameBrushed { get; private set; }
        public float LastFrameVolume { get; private set; }
        public Artifact LastArtifact { get; private set; }

        public System.Action<Vector3, float> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        Vector3 _lastTip;
        bool _hasLast;
        SoilLayer _soil;

        // ---------------- 几何 ----------------

        /// <summary>刷头中心的世界坐标。</summary>
        public Vector3 BrushWorldCenter =>
            brushAnchor != null ? brushAnchor.position : transform.TransformPoint(brushOffset);

        /// <summary>
        /// 刷头最低点（「刷毛面」）的世界高度。
        /// 取四个角的最小 Y，这样刷头有轻微倾角时也以最低处为准。
        /// </summary>
        public float BrushBottomY
        {
            get
            {
                if (brushAnchor == null) return BrushWorldCenter.y;

                Vector3 c = brushAnchor.position;
                Vector3 rx = brushAnchor.right * (brushAnchor.lossyScale.x * 0.5f);
                Vector3 rz = brushAnchor.forward * (brushAnchor.lossyScale.z * 0.5f);

                float m = (c + rx + rz).y;
                m = Mathf.Min(m, (c + rx - rz).y);
                m = Mathf.Min(m, (c - rx + rz).y);
                m = Mathf.Min(m, (c - rx - rz).y);
                return m;
            }
        }

        /// <summary>刷头在 XZ 平面上的覆盖尺寸。</summary>
        public Vector2 EffectiveFootprintSize
        {
            get
            {
                if (brushAnchor == null) return brushSize;

                Vector3 sx = brushAnchor.right * brushAnchor.lossyScale.x;
                Vector3 sz = brushAnchor.forward * brushAnchor.lossyScale.z;

                float w = new Vector2(sx.x, sx.z).magnitude;
                float d = new Vector2(sz.x, sz.z).magnitude;

                return new Vector2(Mathf.Max(0.01f, w), Mathf.Max(0.01f, d));
            }
        }

        /// <summary>刷头在 XZ 上的朝向角（绕世界 Y）。</summary>
        public float BrushYawDegrees
        {
            get
            {
                Vector3 f = brushAnchor != null ? brushAnchor.forward : transform.forward;
                f.y = 0f;
                if (f.sqrMagnitude < 1e-6f) return 0f;
                f.Normalize();
                return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            }
        }

        // ---------------- 主循环 ----------------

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
            LastFrameVolume = 0f;
            LastArtifact = null;

            if ((tip - _lastTip).sqrMagnitude >= minMove * minMove)
                Process(tip);

            _lastTip = tip;
        }

        void Process(Vector3 tip)
        {
            var soil = FindSoil();
            if (soil == null) return;

            Vector3 centerXZ = new Vector3(tip.x, 0f, tip.z);

            if (blockOutsideTrench && TrenchSpace.Configured &&
                !TrenchSpace.IsInsideDigArea(centerXZ))
                return;

            Vector2 footprint = EffectiveFootprintSize;
            float surfaceY = soil.GetMaxHeightInArea(centerXZ, footprint, BrushYawDegrees);
            float brushBottom = BrushBottomY;

            // 刷毛面没碰到土，不削
            if (brushBottom >= surfaceY) return;

            float floorY = Mathf.Max(brushBottom, surfaceY - maxDepthPerFrame);
            floorY = Mathf.Max(floorY, soil.BottomWorldY);
            if (floorY >= surfaceY) return;

            float removed = soil.BrushLooseSoil(centerXZ, footprint, BrushYawDegrees,
                                               floorY, maxDepthPerFrame);
            if (removed <= 0f) return;

            LastFrameBrushed = true;
            LastFrameVolume = removed;
            LastArtifact = ArtifactRegistry.FindAt(centerXZ);

            OnBrushed?.Invoke(centerXZ, removed);

            if (LastArtifact != null && !LastArtifact.OverburdenCleared)
            {
                if (soil.LooseCountInArea(centerXZ, footprint * 1.6f) <= 0)
                {
                    LastArtifact.ClearOverburden();
                    OnArtifactCleared?.Invoke(LastArtifact);
                }
            }

            if (drawDebug)
            {
                Debug.DrawRay(centerXZ, Vector3.up * 0.25f, Color.cyan);
                Debug.DrawRay(centerXZ, new Vector3(footprint.x * 0.5f, 0f, 0f), Color.cyan);
                Debug.DrawRay(centerXZ, new Vector3(0f, 0f, footprint.y * 0.5f), Color.cyan);
            }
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
            Gizmos.DrawWireCube(brushAnchor != null ? brushAnchor.position : BrushWorldCenter,
                new Vector3(EffectiveFootprintSize.x, 0.005f, EffectiveFootprintSize.y));
        }
    }
}
