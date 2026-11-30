using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 铲面组件：挂在铲子模型上，定义一个「正面能铲、反面不能铲」的铲面。
    ///
    /// 设计意图（这是整个铲土交互的唯一入口）
    ///   铲子模型（长铲 / 小铲）各挂一份本组件，只改 bladeSize 就能适配不同型号。
    ///   判定完全由「铲面的位置、朝向、尺寸」驱动，不依赖任何射线。
    ///
    /// 正反面
    ///   铲面的<b>正面</b>由 transform.forward 决定（预制体的蓝色箭头）。
    ///   只有「正面沿法线方向推进」才铲；反向、侧向、静止都不铲。
    ///
    /// 铲多深
    ///   由铲面<b>下沿</b>决定：下沿压到土面下多少，就把那一片削到多深。
    ///   所以玩家要主动把铲子压下去，不是自动往下挖。
    ///
    /// 铲多少
    ///   不设容量上限：铲面扫过多少就削多少，可以一直铲。
    /// </summary>
    [ExecuteAlways]
    public class ShovelBlade : MonoBehaviour
    {
        [Header("铲面锚点（推荐）")]
        [Tooltip("把铲头模型（ShovelHead）拖进来。指定后铲面的位置、尺寸、朝向全部跟随它，" +
                 "做到「看到哪就削到哪」。留空则用下面的 bladeSize / bladeOffset 手动配置")]
        public Transform bladeAnchor;

        [Header("铲面几何（未指定锚点时才生效）")]
        [Tooltip("铲面尺寸：宽 × 深（米）。长铲约 0.30×0.26，小铲约 0.14×0.12")]
        public Vector2 bladeSize = new Vector2(0.30f, 0.26f);

        [Tooltip("铲面相对本物体的偏移。把铲刃那片区域对准模型的实际铲面")]
        public Vector3 bladeOffset = new Vector3(0f, 0f, 0.10f);

        [Tooltip("铲面法线的额外旋转（度）。模型朝向不规范时用它修正")]
        public Vector3 bladeEulerOffset = Vector3.zero;

        [Header("判定")]
        [Tooltip("允许的最大夹角（度）。手的方向偏离法线超过这个角度就不铲")]
        [Range(0f, 89f)] public float maxAngle = 30f;

        [Tooltip("背面容忍度：点积小于这个值就当作铲到反面。0 表示严格区分正反")]
        [Range(-1f, 0.5f)] public float frontThreshold = 0f;

        [Tooltip("手柄移动小于这个距离不判定（米），避免手抖误触")]
        public float minMove = 0.002f;

        [Tooltip("接触容差：铲面下沿在土面上方这个距离内也算扫到（米）。贴着推为 0")]
        public float contactTolerance = 0.05f;

        [Tooltip("贴着推时的最小削层厚度（米）。太小会完全挖不动")]
        public float minShaveDepth = 0.008f;

        [Tooltip("单帧最大下削深度（米），防止快速挥动一帧挖出深坑")]
        public float maxDepthPerFrame = 0.05f;

        [Header("土层")]
        public LayerMask soilLayerMask = ~0;

        [Tooltip("挖到隔梁外时是否拦截")]
        public bool blockOutsideTrench = true;

        [Header("联动")]
        [Tooltip("铲斗状态。装满后本铲面会停止工作，直到倒土完成")]
        public DigTool digTool;

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 运行时 ----------
        Vector3 _lastTipWorld;
        bool _hasLast;

        /// <summary>最近一次铲土命中的世界点。供粒子/音效用。</summary>
        public Vector3 LastHitPoint { get; private set; }

        /// <summary>这一帧是否真的铲到土了。</summary>
        public bool LastFrameDug { get; private set; }

        /// <summary>这一帧铲掉的体积。</summary>
        public float LastFrameVolume { get; private set; }

        /// <summary>本帧铲面朝向与移动方向的点积，调试用。</summary>
        public float LastDot { get; private set; }

        public System.Action<Vector3, float> OnScooped;
        public System.Action<Vector3> OnBlocked;

        // ---------- 铲面的世界参数 ----------

        /// <summary>
        /// 铲面实际尺寸（宽 × 深，米）。
        ///
        /// 指定了 bladeAnchor 时，直接读锚点的世界缩放：
        ///   锚点通常是 ShovelHead 这个扁立方体，scale = (0.30, 0.015, 0.26)，
        ///   所以宽度 = |scale.x|，深度 = |scale.z|。
        /// 这样模型一改大小，判定面自动跟着变，不需要两处手动同步。
        /// </summary>
        public Vector2 EffectiveBladeSize
        {
            get
            {
                if (bladeAnchor == null) return bladeSize;
                Vector3 s = bladeAnchor.lossyScale;
                return new Vector2(Mathf.Abs(s.x), Mathf.Abs(s.z));
            }
        }

        /// <summary>铲面中心的世界坐标（含高度）。</summary>
        public Vector3 BladeWorldCenter
        {
            get
            {
                if (bladeAnchor != null) return bladeAnchor.position;
                Vector3 local = bladeOffset;
                return transform.TransformPoint(local);
            }
        }

        /// <summary>铲面法线（正面朝向）的世界方向。</summary>
        public Vector3 BladeWorldNormal
        {
            get
            {
                if (bladeAnchor != null)
                {
                    // 锚点可能带俯仰/横滚，压平到水平面再归一化，
                    // 这样「正面」始终是一个水平方向，符合削土平面的需要
                    Vector3 f = bladeAnchor.forward;
                    f.y = 0f;
                    if (f.sqrMagnitude > 1e-6f) return f.normalized;
                    return transform.forward;
                }

                Quaternion q = transform.rotation * Quaternion.Euler(bladeEulerOffset);
                return q * Vector3.forward;
            }
        }

        /// <summary>铲面中心在 XZ 上的朝向角（绕世界 Y），供土层的旋转矩形用。</summary>
        public float BladeYawDegrees
        {
            get
            {
                Vector3 n = BladeWorldNormal;
                n.y = 0f;
                if (n.sqrMagnitude < 1e-6f) return transform.eulerAngles.y;
                return Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>铲面下沿的世界高度。</summary>
        public float BladeBottomY => BladeWorldCenter.y;

        void Awake()
        {
            _hasLast = false;
            if (digTool == null) digTool = GetComponent<DigTool>();
        }

        void Update()
        {
            Vector3 tip = BladeWorldCenter;

            if (!_hasLast)
            {
                _lastTipWorld = tip;
                _hasLast = true;
                return;
            }

            LastFrameDug = false;
            LastFrameVolume = 0f;

            Process(tip);

            _lastTipWorld = tip;
        }

        /// <summary>
        /// 铲斗是否允许继续铲。
        /// 现在不设容量限制，永远返回 true；保留这个方法是为了以后
        /// 如果需要「倒土中禁止铲」之类的临时状态，有地方可挂。
        /// </summary>
        bool CanDigNow()
        {
            if (digTool == null) return true;
            return !digTool.IsDumping;      // 只有倒土过程中不能铲
        }

        void Process(Vector3 tip)
        {
            // 不设容量上限：只要铲面正面扫到土就削，可以一直铲。
            // （之前的 CanDigNow() 会在装满后直接 return，
            //   而容量 4L 一次铲就填满，表现为「只能铲一次」。已移除。）
            Vector3 moveVec = tip - _lastTipWorld;
            float move = moveVec.magnitude;

            // ① 必须移动
            if (move < minMove) return;

            Vector3 moveDir = moveVec / move;

            // ② 方向判定：移动方向必须在铲面法线的正面一侧，且夹角不超过 maxAngle
            Vector3 normal = BladeWorldNormal;
            float dot = Vector3.Dot(moveDir, normal);
            LastDot = dot;

            if (dot < frontThreshold) return;                       // 反面 / 侧向
            if (dot < Mathf.Cos(maxAngle * Mathf.Deg2Rad)) return;  // 夹角过大

            // ③ 找土层
            Vector3 center = tip;
            Vector3 centerXZ = new Vector3(center.x, 0f, center.z);

            if (!TryGetSoil(center, out SoilLayer soil)) return;

            if (blockOutsideTrench && TrenchSpace.Configured &&
                !TrenchSpace.IsInsideDigArea(centerXZ))
            {
                OnBlocked?.Invoke(centerXZ);
                if (drawDebug) Debug.DrawRay(centerXZ, Vector3.up * 0.3f, Color.red);
                return;
            }

            // ④ 接触判定 + 切削基准
            //
            //    物理模型（这是关键，之前写错了）
            //      铲面下沿就是「刀口」，刀口在空间中的高度＝这一刀削到的底面。
            //      刀口低于土面 → 削到刀口高度；
            //      刀口高于土面 → 没碰到土，不削。
            //
            //    为什么之前「只能铲一下」
            //      旧写法用 targetFloor = surfaceY - cutDepth，
            //      土每被削一次 surfaceY 就降一点，下一帧算出的目标又更低，
            //      于是铲子停在原地也能一直往下啃；等 sink 超过容差就突然停住。
            //      而土面持续下沉后，刀口相对土面越来越「高」，
            //      最终整片区域都超出容差，彻底铲不动。
            //
            //    现在：刀口高度是绝对基准。
            //      横向扫到新土 → 新土高于刀口 → 继续削；
            //      扫到已削平的地方 → 土面已等于刀口 → 无可削，自然滑过。
            //      连续、可控，也不会自我下沉。
            //
            //    注意用「铲面范围内最高土面」而不是中心点：
            //      铲面边缘可能还压着没挖的土，只查中心会误判成已挖平。
            Vector2 effSize = EffectiveBladeSize;
            float surfaceY = soil.GetMaxHeightInArea(centerXZ, effSize, BladeYawDegrees);
            float bladeBottom = BladeBottomY;

            if (bladeBottom >= surfaceY) return;   // 刀口没入土，削不到

            // 单帧最多削 maxDepthPerFrame，防止快速挥动一帧挖出深坑。
            // 下一帧如果刀口仍在土面下，会继续削到刀口高度。
            float targetFloor = Mathf.Max(bladeBottom, surfaceY - maxDepthPerFrame);
            targetFloor = Mathf.Max(targetFloor, soil.BottomWorldY);
            if (targetFloor >= surfaceY) return;   // 无土可削

            // ⑥ 整片削平
            float removed = soil.ScoopArea(centerXZ, effSize, BladeYawDegrees, targetFloor);
            if (removed <= 0f) return;

            LastHitPoint = centerXZ;
            LastFrameDug = true;
            LastFrameVolume = removed;

            // 装载量只用于 UI 显示，不再影响能否继续铲
            if (digTool != null) digTool.AddLoad(removed);

            OnScooped?.Invoke(centerXZ, removed);

            if (drawDebug)
            {
                Debug.DrawLine(_lastTipWorld, tip, Color.green);
                DrawBladeGizmo(center, Color.green);
            }
        }

        /// <summary>
        /// 找铲面附近的土层。
        ///
        /// 不能只用「从上方往下打射线」：铲面贴着土面推时，射线可能刚好擦过表面，
        /// 拿到的点不在铲面覆盖范围内。所以改成在铲面覆盖的区域内采样几个点，
        /// 取最近的土层。
        /// </summary>
        bool TryGetSoil(Vector3 worldCenter, out SoilLayer soil)
        {
            soil = null;

            // ① 先在铲面覆盖区域内采样（中心 + 四角），找到就直接用
            Quaternion rot = Quaternion.Euler(0f, BladeYawDegrees, 0f);
            Vector2 effSize = EffectiveBladeSize;
            float hw = effSize.x * 0.5f;
            float hd = effSize.y * 0.5f;

            Vector2[] samples =
            {
                new Vector2(0f, 0f),
                new Vector2(-hw * 0.8f, -hd * 0.8f),
                new Vector2( hw * 0.8f, -hd * 0.8f),
                new Vector2(-hw * 0.8f,  hd * 0.8f),
                new Vector2( hw * 0.8f,  hd * 0.8f),
            };

            const float probeUp = 0.30f;
            const float probeDown = 1.20f;

            foreach (var s in samples)
            {
                Vector3 p = worldCenter + rot * new Vector3(s.x, 0f, s.y);
                Vector3 start = p + Vector3.up * probeUp;

                if (Physics.Raycast(start, Vector3.down, out RaycastHit hit,
                                    probeUp + probeDown, soilLayerMask, QueryTriggerInteraction.Ignore))
                {
                    var sl = hit.collider.GetComponentInParent<SoilLayer>();
                    if (sl != null) { soil = sl; return true; }
                }
            }

            return false;
        }

        void DrawBladeGizmo(Vector3 center, Color c)
        {
            var saved = Gizmos.matrix;
            Quaternion q = Quaternion.Euler(0f, BladeYawDegrees, 0f);
            Gizmos.matrix = Matrix4x4.TRS(center, q, Vector3.one);
            Gizmos.color = c;
            Vector2 gs = EffectiveBladeSize;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(gs.x, 0.01f, gs.y));
            Gizmos.matrix = saved;
        }

        void OnDrawGizmosSelected()
        {
            Vector3 center = BladeWorldCenter;
            Quaternion q = Quaternion.Euler(0f, BladeYawDegrees, 0f);

            // 铲面
            var saved = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(center, q, Vector3.one);
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Vector2 gs = EffectiveBladeSize;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(gs.x, 0.01f, gs.y));
            Gizmos.matrix = saved;

            // 锚点连到控制器的辅助线，方便看清铲面挂在哪
            if (bladeAnchor != null)
            {
                Gizmos.color = new Color(0.5f, 0.5f, 1f, 0.6f);
                Gizmos.DrawLine(transform.position, center);
            }

            // 法线（正面朝向）
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(center, BladeWorldNormal * 0.25f);

            // 允许的角度锥
            Gizmos.color = new Color(1f, 0.8f, 0f, 0.5f);
            Vector3 n = BladeWorldNormal;
            Vector3 right = Vector3.Cross(Vector3.up, n).normalized;
            if (right.sqrMagnitude > 0.001f)
            {
                Quaternion r1 = Quaternion.AngleAxis(maxAngle, right);
                Quaternion r2 = Quaternion.AngleAxis(-maxAngle, right);
                Gizmos.DrawRay(center, r1 * n * 0.25f);
                Gizmos.DrawRay(center, r2 * n * 0.25f);
            }
        }
    }
}
