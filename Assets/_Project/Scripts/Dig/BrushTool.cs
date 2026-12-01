using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：削掉覆盖在文物上的浮土。
    ///
    /// 逻辑和铲子完全一致，只换了一个落点方法
    ///   铲子 → SoilLayer.ScoopArea（削所有土）
    ///   刷子 → SoilLayer.BrushLooseSoil（只削标记为浮土的格子）
    ///
    /// 相同的部分
    ///   · 判定面就是刷头模型本身（位置、尺寸、朝向都跟着它走）
    ///   · 接触模型：「刷头下沿」是绝对基准，下沿低于土面才削
    ///   · 单帧最多削 maxDepthPerFrame，防止快速挥动挖出深坑
    ///   · 有位移才处理（minMove），站着不动不会凭空削
    ///   · 取范围内最高土面，而不是中心点，避免边缘压着土却判成已刷平
    ///
    /// 去掉的部分
    ///   铲子有「正面方向」判定（推土才有方向性），刷子不需要 ——
    ///   刷子往哪个方向擦都能带走浮土，所以完全不判方向。
    ///
    /// 为什么不再用瞄准/吸附那套
    ///   之前为了「够不到」加过射线瞄准和最近点吸附，结果时灵时不灵。
    ///   现在把刷头放到和铲刃同一高度（控制器下方 1.15m），
    ///   玩家用铲子的姿势去刷就一定能碰到，不需要任何补偿逻辑。
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头锚点")]
        [Tooltip("把刷头模型拖进来。作用范围的位置、大小、朝向全部跟随它")]
        public Transform brushAnchor;

        [Header("兜底（未指定锚点时生效）")]
        [Tooltip("刷头相对本物体的局部偏移")]
        public Vector3 brushOffset = new Vector3(0f, -1.15f, 0.30f);

        [Tooltip("刷头在 XZ 上的覆盖尺寸")]
        public Vector2 brushSize = new Vector2(0.24f, 0.24f);

        [Header("削土")]
        [Tooltip("刷头每帧最多削掉多深（米）")]
        public float maxDepthPerFrame = 0.05f;

        [Tooltip("单次移动小于这个距离不处理（米）")]
        public float minMove = 0.002f;

        [Tooltip("不许刷到探方外")]
        public bool blockOutsideTrench = true;

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        /// <summary>本帧是否削到浮土。</summary>
        public bool LastFrameBrushed { get; private set; }

        /// <summary>本帧削掉浮土的体积（m³）。</summary>
        public float LastFrameVolume { get; private set; }

        /// <summary>本帧刷到的文物。</summary>
        public Artifact LastArtifact { get; private set; }

        public System.Action<Vector3, float> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        Vector3 _lastTipWorld;
        bool _hasLast;
        SoilLayer _soil;

        // ---------------- 几何（和 ShovelBlade 一一对应） ----------------

        /// <summary>刷头中心的世界坐标。</summary>
        public Vector3 BrushWorldCenter =>
            brushAnchor != null ? brushAnchor.position : transform.TransformPoint(brushOffset);

        /// <summary>
        /// 刷头最低点的世界高度。
        /// 刷头有倾角时最低点是四个角之一，不是中心，所以取四角的最小 Y。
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

        /// <summary>刷头在 XZ 平面上的覆盖尺寸（倾斜时会按投影缩短）。</summary>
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

        /// <summary>刷头在 XZ 上的朝向角（绕世界 Y），供土层旋转矩形用。</summary>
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

        void Awake()
        {
            _hasLast = false;
        }

        void Update()
        {
            Vector3 tip = BrushWorldCenter;

            if (!_hasLast)
            {
                _lastTipWorld = tip;
                _hasLast = true;
                return;
            }

            LastFrameBrushed = false;
            LastFrameVolume = 0f;
            LastArtifact = null;

            if ((tip - _lastTipWorld).sqrMagnitude >= minMove * minMove)
                Process(tip);

            _lastTipWorld = tip;
        }

        void Process(Vector3 tip)
        {
            var soil = FindSoil();
            if (soil == null) return;

            Vector3 centerXZ = new Vector3(tip.x, 0f, tip.z);

            if (blockOutsideTrench && TrenchSpace.Configured &&
                !TrenchSpace.IsInsideDigArea(centerXZ))
                return;

            // ① 接触判定：刷头下沿就是「刀口」，绝对基准。
            //    下沿比土面高 → 没碰到浮土，不削。
            Vector2 footprint = EffectiveFootprintSize;
            float surfaceY = soil.GetMaxHeightInArea(centerXZ, footprint, BrushYawDegrees);
            float brushBottom = BrushBottomY;

            if (brushBottom >= surfaceY) return;

            // ② 单帧最多削 maxDepthPerFrame；下一帧下沿仍在土面下就继续削。
            float targetFloor = Mathf.Max(brushBottom, surfaceY - maxDepthPerFrame);
            targetFloor = Mathf.Max(targetFloor, soil.BottomWorldY);
            if (targetFloor >= surfaceY) return;

            // ③ 整片削平 —— 和铲子唯一的区别就在这一行
            float removed = soil.BrushLooseSoil(centerXZ, footprint, BrushYawDegrees,
                                               targetFloor, maxDepthPerFrame);
            if (removed <= 0f) return;

            LastFrameBrushed = true;
            LastFrameVolume = removed;
            LastArtifact = ArtifactRegistry.FindAt(centerXZ);

            OnBrushed?.Invoke(centerXZ, removed);

            // ④ 这一片的浮土削光了就收尾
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
                float r = footprint.x * 0.5f;
                Debug.DrawRay(centerXZ, new Vector3(r, 0f, 0f), Color.cyan);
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
            Gizmos.DrawWireCube(BrushWorldCenter,
                new Vector3(EffectiveFootprintSize.x, 0.01f, EffectiveFootprintSize.y));
        }
    }
}
