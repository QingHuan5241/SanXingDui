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
        /// <summary>兼容旧场景数据。现在两种土都能铲，这个枚举不影响行为。</summary>
        public enum TargetSoil
        {
            Normal = 0,
            Loose = 1,
        }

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
        [Range(0f, 89f)] public float maxAngle = 15f;

        [Tooltip("背面容忍度：点积小于这个值就当作铲到反面。0 表示严格区分正反")]
        [Range(-1f, 0.5f)] public float frontThreshold = 0f;

        [Tooltip("翻转铲子的正反面。\n" +
                 "默认铲面的正面朝着控制器前方（往前推挖土）。\n" +
                 "如果发现推的方向反了、该挖的地方挖不到、反而从后面能铲到，勾上这个。")]
        public bool flipBladeSide = false;

        [Tooltip("手柄移动小于这个距离不判定（米），避免手抖误触")]
        public float minMove = 0.002f;

        [Tooltip("接触容差：铲面下沿在土面上方这个距离内也算扫到（米）。贴着推为 0")]
        public float contactTolerance = 0.05f;

        [Tooltip("判定范围放大系数。1 = 严格等于铲面投影。\n" +
                 "略大于 1 可以让「看起来扫过」的地方确实被削掉，\n" +
                 "避免视觉上有重叠、实际却留一条窄土。")]
        [Range(1f, 1.6f)] public float footprintScale = 1.15f;

        [Tooltip("贴着推时的最小削层厚度（米）。太小会完全挖不动")]
        public float minShaveDepth = 0.008f;

        [Tooltip("单次处理最多下削深度（米）。\n" +
                 "太大会让快速挥动一下子挖出深坑，太小则扫一下只削薄薄一层，\n" +
                 "要扫很多次才见底，感觉像「扫过了还留一截」。")]
        public float maxDepthPerFrame = 0.12f;

        [Header("土层")]
        [Tooltip("兼容旧场景数据。现在两种土都能铲，这个字段不影响切削。")]
        public TargetSoil targetSoil = TargetSoil.Normal;

        public LayerMask soilLayerMask = ~0;

        [Tooltip("挖到隔梁外时是否拦截")]
        public bool blockOutsideTrench = true;

        [Header("联动")]
        [Tooltip("铲斗状态。装满后本铲面会停止工作，直到倒土完成")]
        public DigTool digTool;

        [Header("调试")]
        public bool drawDebug = false;

        [Header("跟随手柄射线")]
        [Tooltip("开启后铲头沿手柄指向（forward）摆放，并跟着手柄一起转向。\n" +
                 "关闭时铲头固定挂在控制器本地坐标的 bladeOffset 位置（老行为，看起来总是朝下）。")]
        public bool followControllerRay = true;

        [Tooltip("铲头沿手柄射线伸出多远（米）。越大越像长柄铲，越小手感越接近手持铲头")]
        public float rayDistance = 0.55f;

        [Tooltip("铲面相对手柄指向的俯仰角（度）。0 = 铲面垂直手柄指向（像正对着推），\n" +
                 "负值让铲刃往下压，正值让铲刃往上翘。一般 -20 到 -40 之间最像铲子")]
        public float rayPitch = -30f;

        [Tooltip("铲头视觉模型是否跟随（留空则自动找 bladeAnchor）")]
        public Transform rayVisual;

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

        /// <summary>最近一次碰到的文物（没碰到则为 null）。</summary>
        public Artifact LastTouchedArtifact { get; private set; }

        public System.Action<Vector3, float> OnScooped;
        public System.Action<Vector3> OnBlocked;

        /// <summary>铲到文物保护范围时触发（参数：被碰到的文物、接触点）。</summary>
        public System.Action<Artifact, Vector3> OnTouchedArtifact;

        // ---------- 铲面的世界参数 ----------

        /// <summary>
        /// 铲面实际尺寸（宽 × 深，米）—— 沿铲面自身两条边量，不是投影。
        ///
        /// 指定了 bladeAnchor 时直接读锚点的世界缩放：
        ///   锚点通常是 ShovelHead 这个扁立方体，scale = (0.30, 0.015, 0.26)，
        ///   Y 是最薄的那一轴，也就是铲面的「厚度」，所以面内的两条边是 X 和 Z。
        /// 模型一改大小，这里自动跟着变，不需要两处手动同步。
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

        /// <summary>
        /// 铲面法线（正面朝向）的世界方向 —— 垂直于铲面。
        ///
        /// 扁立方体的最薄轴是局部 Y，所以它的面法线就是 transform.up。
        /// 一个平板有两个面，默认取「朝控制器前方」的那一面作为正面，
        /// 这样玩家往前推时推的是铲子的正面，而不是背面。
        ///
        /// flipBladeSide 可以把这个选择反过来。
        /// 模型本身的朝向（局部 up 对着哪边）如果和预期相反，
        /// 就会表现为「往前推挖不到、往回拉反而能挖」，勾上即可。
        /// </summary>
        public Vector3 BladeWorldNormal
        {
            get
            {
                if (bladeAnchor != null)
                {
                    Vector3 n = bladeAnchor.up;
                    // 选「朝控制器前方」的那一面作为正面；flipBladeSide 时反过来
                    bool wantForward = !flipBladeSide;
                    bool isForward = Vector3.Dot(n, transform.forward) >= 0f;
                    if (isForward != wantForward) n = -n;
                    return n.normalized;
                }

                Quaternion q = transform.rotation * Quaternion.Euler(bladeEulerOffset);
                Vector3 f = q * Vector3.forward;
                return flipBladeSide ? -f : f;
            }
        }

        /// <summary>
        /// 铲面的水平推进方向（法线在 XZ 平面上的投影，归一化）。
        ///
        /// 为什么方向判定用它而不是完整法线：
        ///   铲面是斜的（画面里约 65°），法线会朝斜上方。
        ///   而手柄的实际移动基本是水平的，若拿水平位移去比斜法线，
        ///   光是「笔直往前推」就已经差了 20 多度，10° 的容差永远过不了。
        ///   玩家真正在控制的是「往哪个方向扫」，所以取水平投影来判定。
        /// 法线本身仍然垂直于铲面，用于显示和取「正面」。
        /// </summary>
        public Vector3 BladeHeadingXZ
        {
            get
            {
                Vector3 n = BladeWorldNormal;
                n.y = 0f;
                if (n.sqrMagnitude > 1e-6f) return n.normalized;

                Vector3 f = transform.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            }
        }

        /// <summary>
        /// 铲面在 XZ 平面上的覆盖尺寸（用于土层的高度场切削）。
        ///
        /// 铲面倾斜时，它在水平面上的投影会变小：
        ///   宽度方向几乎不受影响（0.30），
        ///   深度方向会按倾角缩短（0.26 → 约 0.11）。
        /// 这样「看到多大就削多大」，不会比视觉上的铲面还宽。
        /// </summary>
        public Vector2 EffectiveFootprintSize
        {
            get
            {
                if (bladeAnchor == null)
                    return bladeSize * Mathf.Max(1f, footprintScale);

                Vector3 sx = bladeAnchor.right * bladeAnchor.lossyScale.x;
                Vector3 sz = bladeAnchor.forward * bladeAnchor.lossyScale.z;

                float w = new Vector2(sx.x, sx.z).magnitude;
                float d = new Vector2(sz.x, sz.z).magnitude;

                // 放大一点：铲面倾斜后深度方向上投影只有 11cm，
                // 而玩家看到的是整块铲头。判定刚好等于投影时，
                // 相邻两铲之间会漏掉一条很窄的土，看着像「扫过了却没挖到」。
                float k = Mathf.Max(1f, footprintScale);

                return new Vector2(Mathf.Max(0.01f, w) * k, Mathf.Max(0.01f, d) * k);
            }
        }

        /// <summary>铲面中心在 XZ 上的朝向角（绕世界 Y），供土层的旋转矩形用。</summary>
        public float BladeYawDegrees
        {
            get
            {
                Vector3 h = BladeHeadingXZ;
                return Mathf.Atan2(h.x, h.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>
        /// 铲面最低点（刀口）的世界高度。
        /// 铲面倾斜时最低点是四个角之一，不是中心，所以取四角的最小 Y。
        /// </summary>
        public float BladeBottomY
        {
            get
            {
                if (bladeAnchor == null) return BladeWorldCenter.y;

                Vector3 c = bladeAnchor.position;
                Vector3 rx = bladeAnchor.right * (bladeAnchor.lossyScale.x * 0.5f);
                Vector3 rz = bladeAnchor.forward * (bladeAnchor.lossyScale.z * 0.5f);

                float m = (c + rx + rz).y;
                m = Mathf.Min(m, (c + rx - rz).y);
                m = Mathf.Min(m, (c - rx + rz).y);
                m = Mathf.Min(m, (c - rx - rz).y);
                return m;
            }
        }

        void Awake()
        {
            _hasLast = false;
            if (digTool == null) digTool = GetComponent<DigTool>();
        }

        void Update()
        {
            // 跟随手柄射线要在取铲面位置之前做，
            // 否则这一帧用的还是上一帧的铲头位置。
            FollowControllerRay();

            Vector3 tip = BladeWorldCenter;

            if (!_hasLast)
            {
                _lastTipWorld = tip;
                _hasLast = true;
                return;
            }

            LastFrameDug = false;
            LastFrameVolume = 0f;
            LastTouchedArtifact = null;

            Process(tip);

            _lastTipWorld = tip;
        }

        /// <summary>
        /// 退出运行/销毁时把铲子还原成原始姿态。
        ///
        /// 这一步是必须的：
        ///   跟随射线会在运行时改各部件的 localPosition，
        ///   而 Unity 退出 Play 时会把「当前的 Transform 值」写回场景。
        ///   不还原的话，每运行一次铲杆铲头的位置就被覆盖一次，
        ///   几次之后场景里的原始姿态就彻底丢了。
        ///
        /// 注意不能放在 OnDisable 里 —— ToolSwitcher 切工具时会 enabled=false，
        /// 那样每切一次工具铲子就跳回原位再跳回来，视觉上会闪。
        /// 只在真正退出运行时（销毁）还原。
        /// </summary>
        void OnApplicationQuit()
        {
            RestoreOriginPose();
        }

        void OnDestroy()
        {
            RestoreOriginPose();
        }

        void RestoreOriginPose()
        {
            if (_originPos == null || _originRot == null) return;
            if (_parts == null || _originPos.Length != _parts.Count) return;

            for (int i = 0; i < _parts.Count; i++)
            {
                var p = _parts[i];
                if (p == null) continue;
                p.localPosition = _originPos[i];
                p.localRotation = _originRot[i];
            }
        }

        /// <summary>
        /// 把整把铲子沿手柄射线摆放。
        ///
        /// 关键要求：杆和铲头之间的相对位置必须完全不变。
        ///   铲头挂在杆的末端（铲头 y=-1.206，杆 y=-0.575），
        ///   如果两者各挪各的，铲子就散架了。
        ///
        /// 做法
        ///   把这把铲子当成一个刚体：
        ///   所有部件的原始本地位置（相对控制器）先算出一个整体，
        ///   再用同一个旋转变换和平移变换把整组搬过去。
        ///   因为用的是同一个 transform，部件之间的相对关系天然保持不变。
        ///
        /// 变换可以理解为：
        ///   原姿态下铲子从控制器前方 0.55m 处「朝下挂着」，
        ///   现在改成沿手柄 forward 方向伸出 0.55m，
        ///   整体绕控制器原点旋转到「指向手柄前方」的姿态。
        ///
        /// 只改变摆放，切削判定、限速、粒子等逻辑一概不动。
        /// </summary>
        void FollowControllerRay()
        {
            if (!followControllerRay) return;

            CollectParts();
            if (_parts == null || _parts.Count == 0) return;

            // 记录原始姿态，作为模板
            if (_originRot == null || _originRot.Length != _parts.Count)
            {
                _originPos = new Vector3[_parts.Count];
                _originRot = new Quaternion[_parts.Count];
                for (int i = 0; i < _parts.Count; i++)
                {
                    _originPos[i] = _parts[i].localPosition;
                    _originRot[i] = _parts[i].localRotation;
                }

                // 铲子原始姿态下的「指向」：从控制器出发、指向铲头（最远那个部件）的方向。
                // 不能用固定的 Vector3.down —— 铲子本来就带一点前倾，
                // 用 down 会导致整体旋转角度算偏，铲子歪着伸出去。
                int far = 0;
                float best = -1f;
                for (int i = 0; i < _parts.Count; i++)
                {
                    float d = _originPos[i].magnitude;
                    if (d > best) { best = d; far = i; }
                }
                _originDir = best > 1e-4f ? _originPos[far].normalized : Vector3.down;
            }

            // 把「原始指向」转到手柄 forward 方向，再按 rayPitch 压一下铲刃
            Quaternion toRay = Quaternion.FromToRotation(_originDir, transform.forward);
            toRay *= Quaternion.AngleAxis(rayPitch, Vector3.right);

            // 整体沿手柄前方推出 rayDistance
            Vector3 push = transform.forward * Mathf.Max(0.05f, rayDistance);

            for (int i = 0; i < _parts.Count; i++)
            {
                var p = _parts[i];
                if (p == null) continue;

                // 用同一个旋转变换作用于原始姿态 → 相对关系不会变
                Vector3 rotatedPos = toRay * _originPos[i];
                Quaternion rotatedRot = toRay * _originRot[i];

                p.localPosition = rotatedPos + push;
                p.localRotation = rotatedRot;
            }
        }

        readonly System.Collections.Generic.List<Transform> _parts =
            new System.Collections.Generic.List<Transform>();
        Vector3[] _originPos;
        Quaternion[] _originRot;
        Vector3 _originDir = Vector3.down;
        bool _partsCollected;

        /// <summary>
        /// 收集属于这把铲子的所有模型部件（杆、铲头、手铲头）。
        /// 它们都是控制器的平级子物体。
        /// </summary>
        void CollectParts()
        {
            if (_partsCollected) return;

            var root = transform;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c == null) continue;

                string n = c.name;
                bool isPart =
                    n == "ShovelShaft" ||
                    n == "ShovelHead" ||
                    n == "HandShovelVisual" ||
                    (n.StartsWith("Shovel") && !n.Contains("Interaction"));

                if (!isPart) continue;
                if (!_parts.Contains(c)) _parts.Add(c);
            }

            _partsCollected = true;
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

            // ② 方向判定：手柄的「水平移动方向」必须对准铲面的水平正面方向，
            //    夹角不超过 maxAngle。反向推、侧向推都不铲。
            Vector3 moveXZ = new Vector3(moveVec.x, 0f, moveVec.z);
            Vector3 heading = BladeHeadingXZ;
            Vector3 gateDir = moveXZ.sqrMagnitude > 1e-10f ? moveXZ.normalized : moveVec / move;

            float dot = Vector3.Dot(gateDir, heading);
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
            Vector2 footprint = EffectiveFootprintSize;
            float surfaceY = soil.GetMaxHeightInArea(centerXZ, footprint, BladeYawDegrees);
            float bladeBottom = BladeBottomY;

            // 判定「有没有东西可铲」一律用 GetMaxHeightInArea 的最高点，
            // 而不是中心点或平均值 —— 中心可能正好在已经挖平的坑里，
            // 而铲面边缘还压着没挖的土，只用中心会误判成「这里没土了」。
            //
            // 注意这里不能再要求 bladeBottom < surfaceY 才铲：
            //   那个写法会让「只剩边缘一小截高土」时整片被一票否决。
            //   玩家把铲子压到已经铲平的高度想再刮一遍，
            //   刀口和大部分格子的土面齐平，只有边缘那块还高一点点，
            //   刀口就会 >= 那块地的高（因为他压不下去了），于是整片 return，
            //   那块土永远铲不掉 —— 这正是「剩一截怎么铲都铲不掉」。
            //
            // 贴面刮削（关键）
            //   铲子贴着已经铲平的地面扫过去时，刀口和土面几乎齐平，
            //   严格按「刀口高度」算的话一刀都削不到，手感就是「滑过去没反应」。
            //   所以当刀口在接触容差内接近土面时，把刀口往下咬 minShaveDepth，
            //   这样贴地一扫也能刮掉薄薄一层，残留的土自然被带走。
            float bite = 0f;
            if (bladeBottom + contactTolerance > surfaceY && bladeBottom < surfaceY)
                bite = minShaveDepth;

            float effectiveBottom = bladeBottom - bite;
            float cutFloor = Mathf.Max(effectiveBottom, soil.BottomWorldY);

            if (cutFloor >= surfaceY) return;   // 无土可削

            // ⑥ 整片削平（沿本帧移动路径补间）
            //
            //    为什么不能只在当前帧位置削一次
            //      铲面每帧只在一个位置切一刀，两帧之间手柄移动过的那段距离
            //      （快速挥动时可达 10cm 以上）完全没有被处理，
            //      于是扫过的路径上会留下一条条没被削到的带子。
            //      玩家会觉得「明明扫过去了却没挖到」。
            //      这里把这一帧的位移按半个铲面细分，每一小步都切一刀，
            //      把整条扫掠路径补满。
            Vector3 fromXZ = new Vector3(_lastTipWorld.x, 0f, _lastTipWorld.z);
            Vector3 toXZ = centerXZ;

            // 步长取铲面深度的一半，保证相邻两刀有重叠、不留缝
            float stepLen = Mathf.Max(0.02f, footprint.y * 0.5f);
            float pathLen = Vector3.Distance(fromXZ, toXZ);
            int steps = Mathf.Clamp(Mathf.CeilToInt(pathLen / stepLen), 1, 16);

            float removed = 0f;

            // 限速要按步数分摊：一帧内会调 steps 次 ScoopArea，
            // 每次都给满 maxDepthPerFrame 的话，累计下削量会是 steps 倍，
            // 快速挥动时会一帧挖出一个深坑。
            float perStepLimit = maxDepthPerFrame / steps;

            for (int s = 1; s <= steps; s++)
            {
                Vector3 p = Vector3.Lerp(fromXZ, toXZ, (float)s / steps);
                removed += soil.ScoopArea(p, footprint, BladeYawDegrees,
                                          cutFloor, perStepLimit);
            }

            // 不在这里调用 ClearOverburden。
            // 浮土（Artifact/Overburden 那层）只归刷子，
            // 铲完土应该露出「还盖着浮土的器物」，再用刷子刷掉。

            // 碰到文物：即使这一下没削掉土（已经削到保护高度了）也要上报，
            // 否则玩家会以为「铲不动了」却不知道是撞到了东西。
            if (soil.LastScoopBlockedByArtifact && soil.LastScoopArtifact != null)
            {
                LastTouchedArtifact = soil.LastScoopArtifact;
                OnTouchedArtifact?.Invoke(soil.LastScoopArtifact, centerXZ);
                ArtifactFeedback.Dispatch(soil.LastScoopArtifact, centerXZ);
            }

            if (removed <= 0f) return;

            // 传给粒子/音效的必须是「铲头真正切到土的那个点」：
            //   XZ 用铲面中心，Y 用被削之前的土面高度再抬一点点。
            // 用 surfaceY 而不是 targetFloor：粒子应该从土面冒出来，
            // 而不是从削完之后的新底面往上喷。
            // 之前这里传的是 centerXZ（Y 恒为 0），
            // 所以不管挖多深，粒子永远在地表那个高度冒。
            LastHitPoint = new Vector3(centerXZ.x, surfaceY + 0.01f, centerXZ.z);
            LastFrameDug = true;
            LastFrameVolume = removed;

            // 装载量只用于 UI 显示，不再影响能否继续铲
            if (digTool != null) digTool.AddLoad(removed);

            // 传给粒子/音效的必须是「铲头真正切到土的那个点」：
            //   XZ 用铲面中心，Y 用这一刀削到的底面高度。
            // 之前这里传的是 centerXZ（Y 恒为 0），
            // 所以不管挖多深，粒子永远在地表那个高度冒。
            OnScooped?.Invoke(LastHitPoint, removed);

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
            Vector2 footprint = EffectiveFootprintSize;
            float hw = footprint.x * 0.5f;
            float hd = footprint.y * 0.5f;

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

        /// <summary>
        /// 铲面在场景里画出来的姿态。
        /// 有锚点就用锚点的完整旋转（含俯仰/横滚），判定面和铲头看起来完全重合；
        /// 没锚点时才退回水平面。
        /// </summary>
        Quaternion BladeGizmoRotation
        {
            get
            {
                if (bladeAnchor != null) return bladeAnchor.rotation;
                return Quaternion.Euler(0f, BladeYawDegrees, 0f);
            }
        }

        void DrawBladeGizmo(Vector3 center, Color c)
        {
            var saved = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(center, BladeGizmoRotation, Vector3.one);
            Gizmos.color = c;
            Vector2 gs = EffectiveBladeSize;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(gs.x, 0.005f, gs.y));
            Gizmos.matrix = saved;
        }

        void OnDrawGizmosSelected()
        {
            Vector3 center = BladeWorldCenter;

            // 铲面（和铲头完全重合）
            var saved = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(center, BladeGizmoRotation, Vector3.one);
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Vector2 gs = EffectiveBladeSize;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(gs.x, 0.005f, gs.y));
            Gizmos.matrix = saved;

            // 锚点连到控制器的辅助线，方便看清铲面挂在哪
            if (bladeAnchor != null)
            {
                Gizmos.color = new Color(0.5f, 0.5f, 1f, 0.6f);
                Gizmos.DrawLine(transform.position, center);
            }

            // 法线：垂直于铲面
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(center, BladeWorldNormal * 0.25f);

            // 水平推进方向（真正参与角度判定的方向）
            Gizmos.color = new Color(1f, 0.4f, 0.9f);
            Gizmos.DrawRay(new Vector3(center.x, 0.01f, center.z), BladeHeadingXZ * 0.30f);

            // 允许的角度锥（绕竖直轴，作用在水平推进方向上）
            Gizmos.color = new Color(1f, 0.8f, 0f, 0.5f);
            Vector3 h = BladeHeadingXZ;
            Gizmos.DrawRay(center, Quaternion.AngleAxis(maxAngle, Vector3.up) * h * 0.25f);
            Gizmos.DrawRay(center, Quaternion.AngleAxis(-maxAngle, Vector3.up) * h * 0.25f);
        }
    }
}
