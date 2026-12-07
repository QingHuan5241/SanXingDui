using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 打木桩：布方第二步。在探方外框的四个角各钉一根木桩。
    ///
    /// 交互
    ///   每个桩位上方有一个半透明虚影（带呼吸发光）作为目标提示。
    ///   玩家手持木桩走到虚影附近，挥动砸下去；
    ///   落点离虚影小于 tolerance 米就算钉中，虚影消失、实体桩出现。
    ///   四根都钉完就通知布方流程进入拉绳阶段。
    ///
    /// 为什么用「虚影 + 容差」而不是精确对准
    ///   教学演示里，玩家在 VR 中把 5cm 的桩精确砸到 5cm 的位置上很难受，
    ///   容差 10cm 既能保证「桩打在角上」又能让操作顺畅。
    ///
    /// 桩位
    ///   探方整体是 (digSize + ridgeWidth) 见方，四个角在：
    ///     (0,0) (S,W)  (5,0) (S,E)  (5,5) (N,E)  (0,5) (N,W)
    ///   坐标是这个组件所在物体的本地坐标，所以整个探方挪位置时桩位跟着走。
    /// </summary>
    public class StakeTool : MonoBehaviour
    {
        [Header("桩位")]
        [Tooltip("探方外框边长（米）。应由布方流程在运行时给出")]
        public float trenchSize = 5f;

        [Tooltip("四个桩位的本地坐标。留空则在 Start 里按 trenchSize 自动生成四角")]
        public Vector3[] slotLocalPositions;

        [Tooltip("桩位相对地面的高度偏移（桩底埋入地面以下一点，看起来像钉进去了）")]
        public float stakeGroundOffset = -0.02f;

        [Header("模型")]
        [Tooltip("虚影预制体。留空则用程序化半透明圆柱")]
        public GameObject ghostPrefab;

        [Tooltip("实体桩预制体。留空则用程序化圆柱")]
        public GameObject stakePrefab;

        [Tooltip("探方根物体（Trench）。\n" +
                 "桩位坐标以它为参照，但桩模型挂在模型父物体下 —— " +
                 "因为布方阶段 Trench 整棵是隐藏的，挂在它下面会连桩一起看不见。")]
        public Transform trenchRoot;

        [Tooltip("所有桩模型挂在哪个父物体下。建议留空，使用本物体自己的子物体")]
        public Transform modelParent;

        [Header("钉桩判定")]
        [Tooltip("落点离桩位的水平容差（米）。小于这个距离算钉中。\n" +
                 "0.35 相当于「站在桩旁边伸手能够到」，比真实打桩宽松很多，" +
                 "但 VR 里让玩家精确对准 5cm 的桩太难操作。")]
        public float tolerance = 0.35f;

        [Tooltip("按住侧键多久算有效（秒）")]
        public float holdDuration = 0.25f;

        [Tooltip("向下挥动需要累计下移多少米才算打桩成功。\n" +
                 "0.1 米是很轻松的下压动作，稍微往下一带就能触发。")]
        public float downSwingDistance = 0.10f;

        [Tooltip("往上抬多少米算这次挥手作废、重新起手")]
        public float upResetThreshold = 0.06f;

        [Tooltip("是否也接受左手侧键")]
        public bool allowLeftGrip = true;

        [Tooltip("失败提示的冷却时间（秒），避免连按刷屏")]
        public float failHintCooldown = 2f;

        [Tooltip("打桩成功后的静默期（秒）。\n" +
                 "这段时间内不弹「走近一点」的失败提示，" +
                 "让「已打 N/4」的成功提示能完整显示。\n" +
                 "因为玩家打完一根通常还按着侧键，不静默就会立刻被判成离下一根太远。")]
        public float successHintHold = 1.5f;

        [Header("反馈")]
        public AudioSource audioSource;
        public AudioClip stakeClip;
        public float hapticAmplitude = 0.5f;
        public float hapticDuration = 0.15f;

        [Header("虚影呼吸")]
        public float pulseSpeed = 2.2f;
        public float pulseMinAlpha = 0.18f;
        public float pulseMaxAlpha = 0.45f;

        [Header("高光")]
        [Tooltip("普通虚影的颜色（绿色）")]
        public Color normalGhostColor = new Color(0.35f, 0.85f, 0.45f);

        [Tooltip("被手柄对准时的颜色（亮黄白）")]
        public Color highlightColor = new Color(0.95f, 1.00f, 0.75f);

        [Tooltip("高光时的透明度范围（比普通虚影更实）")]
        public float highlightMinAlpha = 0.70f;
        public float highlightMaxAlpha = 0.92f;

        [Header("顺序闪烁（拉绳阶段）")]
        [Tooltip("实体木桩钉好后的颜色。拉绳阶段闪烁时以它为基准来回跳")]
        public Color placedStakeColor = new Color(0.55f, 0.40f, 0.24f);

        [Tooltip("「下一个该连的桩」闪的暗色")]
        public Color beckonColorDark = new Color(0.30f, 0.75f, 0.40f);

        [Tooltip("「下一个该连的桩」闪的亮色")]
        public Color beckonColorBright = new Color(1.00f, 0.85f, 0.30f);

        [Tooltip("闪烁速度（每秒相位增量，越大越快）")]
        public float beckonSpeed = 8f;

        [Header("调试")]
        public bool drawDebug = false;
        public bool logState = true;

        // ---------- 运行时 ----------
        class Slot
        {
            public Vector3 localPos;
            public GameObject ghost;
            public GameObject stake;
            public bool done;
            public Renderer[] ghostRenderers;

            /// <summary>玩家手柄是否正对着这一根（打桩阶段的高光）。</summary>
            public bool highlighted;

            /// <summary>拉绳阶段轮到这一根（顺序闪烁提示）。</summary>
            public bool beckoning;

            /// <summary>
            /// 闪烁结束后需要把实体桩恢复成木色。
            /// 由 SetBeckon 在「从亮到灭」时置位，RestoreStakeColor 处理完清掉。
            /// 没有它的话，颜色会停在最后一次闪到的黄色上。
            /// </summary>
            public bool beckonRestorePending;

            /// <summary>给这个虚影单独设颜色用的属性块。</summary>
            public MaterialPropertyBlock mpb;

            /// <summary>给实体木桩设颜色用的属性块（和虚影分开，避免互相覆盖）。</summary>
            public MaterialPropertyBlock stakeMpb;
        }

        readonly List<Slot> _slots = new List<Slot>();
        bool _active;
        int _doneCount;
        float _pulse;

        // 按住侧键的检测
        Transform _hand;
        InputAction _gripAction;
        float _gripHoldTime;
        float _lastFailHintTime = -99f;
        float _lastSuccessTime = -99f;

        // 下挥追踪
        float _swingAnchorY = -999f;   // 起手基准高度（按住期间的最高点）
        float _swingTravel;            // 从基准往下走了多少米

        /// <summary>已钉好的桩数。</summary>
        public int DoneCount => _doneCount;

        /// <summary>总共需要的桩数。</summary>
        public int TotalCount => _slots.Count;

        /// <summary>
        /// 四根桩的世界坐标，供工程绳取点用。
        /// 顺序按 slotLocalPositions 的原始顺序（西南→东南→东北→西北），
        /// 依次连起来正好绕探方一圈。
        /// </summary>
        public Vector3[] GetSlotWorldPositions()
        {
            var result = new Vector3[_slots.Count];
            for (int i = 0; i < _slots.Count; i++)
                result[i] = transform.TransformPoint(_slots[i].localPos + Vector3.up * stakeGroundOffset);
            return result;
        }

        /// <summary>全部钉完时触发。</summary>
        public event Action<int> OnAllStakesPlaced;

        /// <summary>钉入一根时触发，参数是当前已完成数。</summary>
        public event Action<int> OnStakePlaced;

        /// <summary>钉桩失败时触发，参数是给玩家看的原因。</summary>
        public event Action<string> OnStakeFailed;

        void Awake()
        {
            // 在 Awake 里建输入动作，保证 OnEnable 时已经存在
            BuildInputActions();
        }

        void OnDestroy()
        {
            if (_gripAction != null)
            {
                _gripAction.Disable();
                _gripAction.Dispose();
                _gripAction = null;
            }
        }

        /// <summary>
        /// 读手柄侧键（Grip，中指扣的那个键）。
        ///
        /// 为什么用侧键而不是扳机
        ///   扳机已经用于工具主操作（挖掘/确认），侧键空闲；
        ///   而且侧键是「握住」的感觉，正好对应「把桩按进地里」。
        ///
        /// 路径说明
        ///   &lt;XRController&gt;{RightHand}/gripPressed  右手侧键
        ///   &lt;XRController&gt;{LeftHand}/gripPressed   左手侧键
        /// </summary>
        void BuildInputActions()
        {
            if (_gripAction != null) return;

            _gripAction = new InputAction("StakeGrip", InputActionType.Button);
            _gripAction.AddBinding("<XRController>{RightHand}/gripPressed");
            if (allowLeftGrip)
                _gripAction.AddBinding("<XRController>{LeftHand}/gripPressed");
        }

        void Start()
        {
            EnsureSlots();
            BuildAll();
        }

        void OnEnable()
        {
            // 注意：这里不强制把 _active 设成 true。
            // 本组件常驻运行，开关由布方流程通过 SetPhaseActive 控制；
            // 如果这里设 true，玩家在罗盘阶段就能钉桩了。
            _gripHoldTime = 0f;
            _gripAction?.Enable();

            // 重新启用时把未完成的虚影恢复显示
            foreach (var s in _slots)
            {
                if (s.stake == null) continue;
                s.stake.SetActive(s.done);
                if (s.ghost != null) s.ghost.SetActive(!s.done);
            }
        }

        void OnDisable()
        {
            _gripAction?.Disable();
        }

        /// <summary>由布方流程在进入 Staking 阶段时调用。</summary>
        public void SetTrenchSize(float size)
        {
            // 注意：不能写成 slotLocalPositions = null; EnsureSlots();
            // 那会把已有的 ghost/stake 引用全部丢掉（详见 ResizeSlots 的注释）。
            ResizeSlots(size);
        }

        /// <summary>
        /// 布方流程用它切换「本阶段是否工作」。
        ///
        /// 为什么不用 SetActive
        ///   桩模型就挂在本物体下面，整棵关掉的话桩和虚影会一起消失，
        ///   而玩家在拉绳阶段仍然需要看见四根桩。
        ///   所以这里只切工作状态和模型显隐，组件本身始终运行。
        /// </summary>
        public void SetPhaseActive(bool on)
        {
            if (_active == on) return;
            _active = on;

            if (on)
            {
                // 进入打桩：显示未完成的虚影
                foreach (var s in _slots)
                {
                    if (s.ghost != null) s.ghost.SetActive(!s.done);
                    if (s.stake != null) s.stake.SetActive(s.done);
                }
            }

            // 打桩阶段之外不接管按住侧键
            if (!on) _gripHoldTime = 0f;
        }

        void Update()
        {
            // 外观刷新必须一直跑。
            // 拉绳阶段的「下一个桩闪烁」也靠这里驱动，
            // 只在打桩阶段跑的话，进了拉绳阶段桩就静止不动了。
            UpdatePulse();

            // 只有打桩阶段才接管按住侧键
            if (_active) DetectGripHold();
        }

        // ---------- 桩位与模型 ----------

        void EnsureSlots()
        {
            // 只有「还没建过」才初始化。
            //
            // 这里原来会无条件重建 _slots，问题很大：
            //   SetTrenchSize() 会把 slotLocalPositions 清空再调本方法，
            //   于是 _slots.Clear() 之后新建的 Slot 里 ghost/stake 全是 null，
            //   而场景里那 8 个模型对象还活着 —— 脚本再也拿不到它们。
            //   表现就是：一进入打桩阶段，桩和虚影的引用全断，
            //   颜色改不到、判定也拿不到对象。
            if (_slots.Count > 0) return;

            // 没有显式给坐标就按探方外框算四角
            if (slotLocalPositions == null || slotLocalPositions.Length == 0)
            {
                float s = Mathf.Max(0.5f, trenchSize);
                slotLocalPositions = new[]
                {
                    new Vector3(0f, 0f, 0f),        // 西南
                    new Vector3(s, 0f, 0f),         // 东南
                    new Vector3(s, 0f, s),          // 东北
                    new Vector3(0f, 0f, s),         // 西北
                };
            }

            _slots.Clear();
            foreach (var p in slotLocalPositions)
                _slots.Add(new Slot { localPos = p });

            _doneCount = 0;
        }

        /// <summary>
        /// 探方尺寸变化时重算桩位坐标，但保留已经建好的模型对象。
        ///
        /// 单独写一个方法而不是复用 EnsureSlots：
        ///   桩位坐标要更新，但 ghost/stake 不能丢，
        ///   所以只改 localPos，把模型挪到新位置即可。
        /// </summary>
        void ResizeSlots(float size)
        {
            trenchSize = Mathf.Max(0.5f, size);
            float s = trenchSize;

            var newPositions = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(s, 0f, 0f),
                new Vector3(s, 0f, s),
                new Vector3(0f, 0f, s),
            };

            // 首次调用：走正常的初始化流程
            if (_slots.Count == 0)
            {
                slotLocalPositions = newPositions;
                EnsureSlots();
                return;
            }

            // 已有 slot：只更新坐标，并把模型挪过去
            slotLocalPositions = newPositions;
            for (int i = 0; i < _slots.Count && i < newPositions.Length; i++)
            {
                _slots[i].localPos = newPositions[i];
                Vector3 world = newPositions[i] + Vector3.up * stakeGroundOffset;
                if (_slots[i].ghost != null) _slots[i].ghost.transform.localPosition = world;
                if (_slots[i].stake != null) _slots[i].stake.transform.localPosition = world;
            }
        }

        void BuildAll()
        {
            // 桩模型默认挂在本物体自己下面，不挂 Trench。
            // 布方阶段 Trench 整棵是隐藏的，挂进去会连桩和虚影一起看不见。
            var parent = modelParent != null ? modelParent : transform;

            // 这个组件所在物体要和探方保持同样的位置和朝向，
            // 桩位坐标才能和探方对齐。布方流程会把两者摆成一致。
            if (trenchRoot != null && parent == transform)
            {
                transform.position = trenchRoot.position;
                transform.rotation = trenchRoot.rotation;
            }

            foreach (var s in _slots)
            {
                if (s.ghost == null)
                    s.ghost = MakeGhost(parent, s.localPos + Vector3.up * stakeGroundOffset);

                if (s.stake == null)
                    s.stake = MakeStake(parent, s.localPos + Vector3.up * stakeGroundOffset);

                if (s.stake != null) s.stake.SetActive(s.done);
                if (s.ghost != null) s.ghost.SetActive(!s.done);

                s.ghostRenderers = s.ghost != null ? s.ghost.GetComponentsInChildren<Renderer>(true) : null;
            }
        }

        GameObject MakeGhost(Transform parent, Vector3 localPos)
        {
            GameObject go;
            if (ghostPrefab != null)
            {
                go = Instantiate(ghostPrefab, parent);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "StakeGhost";
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);

                // 虚影：比实体桩粗一点、高一点，看起来像个「目标框」
                go.transform.SetParent(parent, false);
                go.transform.localScale = new Vector3(0.10f, 0.30f, 0.10f);

                var r = go.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = MakeGhostMaterial();
            }

            go.name = "StakeGhost";
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            return go;
        }

        GameObject MakeStake(Transform parent, Vector3 localPos)
        {
            GameObject go;
            if (stakePrefab != null)
            {
                go = Instantiate(stakePrefab, parent);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);

                go.transform.SetParent(parent, false);
                // 木桩：细长圆柱，高 0.6 米
                go.transform.localScale = new Vector3(0.07f, 0.30f, 0.07f);

                var r = go.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = MakeStakeMaterial();
            }

            go.name = "Stake";
            go.transform.localPosition = localPos;
            return go;
        }

        static Material MakeGhostMaterial()
        {
            var sh = Shader.Find("Standard");
            var m = new Material(sh) { name = "StakeGhostMat" };
            m.color = new Color(0.35f, 0.85f, 0.45f, 0.30f);

            // Standard 的透明模式
            m.SetFloat("_Mode", 3);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
            return m;
        }

        Material MakeStakeMaterial()
        {
            var sh = Shader.Find("Standard");
            var m = new Material(sh) { name = "StakeMat" };
            m.color = placedStakeColor;   // 木头色，和闪烁基准保持一致
            return m;
        }

        // ---------- 呼吸发光 ----------

        void UpdatePulse()
        {
            _pulse += Time.deltaTime * pulseSpeed;
            _beckonPulse += Time.deltaTime * beckonSpeed;

            float t = (Mathf.Sin(_pulse) + 1f) * 0.5f;
            float a = Mathf.Lerp(pulseMinAlpha, pulseMaxAlpha, t);

            foreach (var s in _slots)
            {
                // 闪烁的目标对象随状态变：
                //   未钉的桩 → 作用在「虚影」上（玩家要在这里打桩）
                //   已钉的桩 → 作用在「实体木桩」上（拉绳阶段要连它）
                // 原来只处理虚影，而拉绳阶段所有桩都已钉好、虚影是关掉的，
                // 所以闪烁完全看不出来。
                if (s.beckoning)
                {
                    ApplyBeckon(s);
                    continue;
                }

                // 已钉好、但当前不轮到它闪：把实体桩恢复成木色。
                // 不恢复的话，颜色会停在「上一次闪到的那一帧」的黄色上，
                // 玩家连完之后会看到一根卡在亮黄色的桩。
                if (s.done)
                {
                    RestoreStakeColor(s);
                    continue;
                }

                var renderers = s.ghostRenderers;
                if (renderers == null || renderers.Length == 0)
                {
                    if (s.ghost == null) continue;
                    renderers = s.ghost.GetComponentsInChildren<Renderer>(true);
                    s.ghostRenderers = renderers;
                }

                Color baseColor;
                float alpha;

                if (s.highlighted)
                {
                    // 高光（打桩阶段）：偏白、更实
                    baseColor = highlightColor;
                    alpha = Mathf.Lerp(highlightMinAlpha, highlightMaxAlpha, t);
                }
                else
                {
                    // 普通：绿色呼吸
                    baseColor = normalGhostColor;
                    alpha = a;
                }

                SetRendererColor(renderers, baseColor, alpha, s.mpb, s, false);
            }
        }

        /// <summary>
        /// 把实体桩恢复成木色。
        ///
        /// 只在「刚从闪烁状态退出来」时写一次：
        /// 每帧都写没必要，而且会一直覆盖掉别的地方对桩颜色的改动。
        /// </summary>
        void RestoreStakeColor(Slot s)
        {
            if (!s.beckonRestorePending) return;   // 已经是木色，不用管
            if (s.stake == null) return;

            s.beckonRestorePending = false;

            var stakeRenderers = s.stake.GetComponentsInChildren<Renderer>(true);
            SetRendererColor(stakeRenderers, placedStakeColor, 1f, s.stakeMpb, s, true);
        }

        /// <summary>
        /// 让某一根桩闪烁。
        /// 已钉好 → 闪实体木桩；还没钉 → 闪虚影。
        /// </summary>
        void ApplyBeckon(Slot s)
        {
            float k = (Mathf.Sin(_beckonPulse) + 1f) * 0.5f;

            if (s.done && s.stake != null)
            {
                // 实体木桩是不透明的，只改颜色、不改透明度，
                // 靠亮黄和木色的来回切换产生闪烁感。
                var stakeRenderers = s.stake.GetComponentsInChildren<Renderer>(true);
                Color sc = Color.Lerp(placedStakeColor, beckonColorBright, k);
                sc.a = 1f;
                SetRendererColor(stakeRenderers, sc, 1f, s.stakeMpb, s, true);
            }
            else if (s.ghost != null)
            {
                // 虚影是半透明的，颜色和透明度一起跳
                var ghostRenderers = s.ghostRenderers;
                if (ghostRenderers == null || ghostRenderers.Length == 0)
                    ghostRenderers = s.ghost.GetComponentsInChildren<Renderer>(true);

                Color gc = Color.Lerp(beckonColorDark, beckonColorBright, k);
                float ga = Mathf.Lerp(0.45f, 0.95f, k);
                SetRendererColor(ghostRenderers, gc, ga, s.mpb, s, false);
            }
        }

        /// <summary>
        /// 给一批渲染器上色。
        ///
        /// 同时写材质本体和 PropertyBlock：
        ///   材质本体 —— 每个桩都 new 了一份独立材质，改它会正常显示
        ///   PropertyBlock —— 兜底，某些渲染路径下材质本体不刷新
        /// 两条都写能确保颜色一定可见；因为材质本来就是每个桩独立的，
        /// 不会出现「改一个四根一起变」的问题。
        /// </summary>
        void SetRendererColor(Renderer[] renderers, Color color, float alpha,
                              MaterialPropertyBlock block, Slot s, bool isStake)
        {
            if (renderers == null) return;

            Color c = color;
            c.a = alpha;

            foreach (var r in renderers)
            {
                if (r == null) continue;

                // 1) 材质本体
                var mat = r.sharedMaterial;
                if (mat != null)
                {
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
                    else mat.color = c;
                }

                // 2) PropertyBlock 兜底
                if (block == null)
                {
                    if (isStake)
                    {
                        if (s.stakeMpb == null) s.stakeMpb = new MaterialPropertyBlock();
                        block = s.stakeMpb;
                    }
                    else
                    {
                        if (s.mpb == null) s.mpb = new MaterialPropertyBlock();
                        block = s.mpb;
                    }
                }

                r.GetPropertyBlock(block);
                block.SetColor("_Color", c);
                r.SetPropertyBlock(block);
            }
        }

        float _beckonPulse;

        /// <summary>设置哪一根高亮。传 -1 表示都不亮。</summary>
        void SetHighlight(int index)
        {
            for (int i = 0; i < _slots.Count; i++)
                _slots[i].highlighted = (i == index);
        }

        /// <summary>
        /// 拉绳阶段：让「下一个该连的桩」闪烁提示。传 -1 清空。
        ///
        /// 为什么用闪烁而不是常亮
        ///   四根桩分布在 5×5 的四个角，玩家很难判断该连哪一根。
        ///   闪烁比常亮更抓注意力，而且连完一段后目标会跳到下一根，
        ///   用颜色 + 明暗跳动最容易让人一眼跟上。
        /// </summary>
        public void SetBeckon(int index)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                bool want = (i == index);

                // 从「闪」变成「不闪」：标记需要恢复木色。
                // 只在下降沿置位，避免每帧都设置。
                if (s.beckoning && !want && s.done)
                    s.beckonRestorePending = true;

                s.beckoning = want;
            }
        }

        // ---------- 钉桩判定 ----------

        /// <summary>
        /// 按住侧键钉桩。
        ///
        /// 为什么改成按住而不是挥动
        ///   挥动要靠速度阈值判断，实机上很难稳定触发
        ///   （挥太快读不到、挥太慢不算），玩家完全不知道该怎么动。
        ///   按住侧键是确定的动作：站在桩旁、按住、保持一下就好。
        ///
        /// 流程
        ///   按住侧键 → 手离某个桩位足够近 → 保持 holdDuration → 钉入
        ///   按住但离得太远 → 给一次失败提示（带冷却，不会刷屏）
        /// </summary>
        void DetectGripHold()
        {
            if (_gripAction == null) return;

            if (_hand == null) _hand = ResolveHand();
            if (_hand == null) return;

            // 找到离手最近、且还没钉的桩位。
            //
            // 注意：这一段必须放在「是否按住侧键」判断之前。
            // 高光要每帧更新（不看按键），如果放在后面，
            // 玩家不按键时就永远看不到哪一根被对准了。
            Vector3 handLocal = transform.InverseTransformPoint(_hand.position);
            Slot best = null;
            float bestDist = float.MaxValue;
            int bestIndex = -1;

            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (s.done) continue;
                Vector3 d = s.localPos - handLocal;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist < bestDist) { bestDist = dist; best = s; bestIndex = i; }
            }

            // 高光：离得够近就亮
            SetHighlight(best != null && bestDist <= tolerance ? bestIndex : -1);

            if (best == null) return;

            bool held = _gripAction.IsPressed() || KeyboardGripHeld();
            if (!held)
            {
                _gripHoldTime = 0f;
                ResetSwing();
                return;
            }

            // 按住侧键期间，追踪手柄往下走了多少
            UpdateSwing(_hand.position);

            if (bestDist > tolerance)
            {
                // 按住了但离桩太远：累计一会儿再提示，避免刚按下就喊
                _gripHoldTime += Time.deltaTime;

                // 打桩成功后有一小段静默期：
                // 玩家打完一根通常还按着侧键不放，紧接着就会被判成
                // 「离下一根太远」，马上弹出失败提示把成功提示顶掉。
                // 这段时间里不报失败，让「已打 1/4」的提示能看清楚。
                if (Time.time - _lastSuccessTime < successHintHold)
                {
                    _gripHoldTime = 0f;
                    return;
                }

                if (_gripHoldTime > holdDuration)
                    FailHint($"离木桩还差 {(bestDist - tolerance):F1} 米，走近一点");
                return;
            }

            // 位置对了：要同时满足「按住够久」和「向下挥够距离」才算打桩成功。
            //
            // 为什么还要下挥
            //   只按侧键时，玩家站在原地不动就能打完整根桩，
            //   完全没有「把桩按进土里」的动作感。加上一段向下的位移，
            //   动作就和真实打桩对上了，也不会误触。
            _gripHoldTime += Time.deltaTime;

            if (_gripHoldTime >= holdDuration && _swingTravel >= downSwingDistance)
            {
                _gripHoldTime = 0f;
                ResetSwing();
                PlaceStake(best);
            }
        }

        /// <summary>
        /// 追踪手柄向下的位移。
        ///
        /// 规则
        ///   起手基准 anchor 取按住期间的最高点；手柄往下走就累计行程。
        ///   往上抬超过 upResetThreshold 视为重新起手，基准抬高到新的位置。
        ///
        /// 用「累计向下位移」而不是「速度」：
        ///   速度阈值对帧率和采样很敏感，挥快了读不到、挥慢了不达标；
        ///   距离是确定可复现的，玩家慢慢往下压也能触发。
        /// </summary>
        void UpdateSwing(Vector3 handPos)
        {
            if (_swingAnchorY < -900f)
            {
                // 刚开始按：记下基准高度
                _swingAnchorY = handPos.y;
                _swingTravel = 0f;
                return;
            }

            // 比基准还高：把基准抬上去（重新起手）
            if (handPos.y > _swingAnchorY)
            {
                _swingAnchorY = handPos.y;
                _swingTravel = 0f;
                return;
            }

            float travel = _swingAnchorY - handPos.y;

            // 往上回收超过阈值：这次挥手作废，重新起手
            if (travel > downSwingDistance + upResetThreshold)
            {
                _swingAnchorY = handPos.y;
                _swingTravel = 0f;
                return;
            }

            _swingTravel = travel;
        }

        void ResetSwing()
        {
            _swingAnchorY = -999f;
            _swingTravel = 0f;
        }

        /// <summary>编辑器里没有手柄时，用键盘 G 模拟侧键。</summary>
        static bool KeyboardGripHeld()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return kb != null && kb.gKey.isPressed;
        }

        void FailHint(string reason)
        {
            _gripHoldTime = 0f;   // 重置，下次按住重新计

            float now = Time.time;
            if (now - _lastFailHintTime < failHintCooldown) return;
            _lastFailHintTime = now;

            if (logState) Debug.Log($"[木桩] {reason}");
            OnStakeFailed?.Invoke(reason);
        }

        void PlaceStake(Slot s)
        {
            s.done = true;
            _doneCount++;

            // 记录成功时间：接下来 successHintHold 秒内不报失败提示，
            // 让「已打 N/4」能完整显示（玩家通常还按着侧键）
            _lastSuccessTime = Time.time;
            _gripHoldTime = 0f;

            if (s.ghost != null) s.ghost.SetActive(false);
            if (s.stake != null) s.stake.SetActive(true);

            if (audioSource != null && stakeClip != null)
                audioSource.PlayOneShot(stakeClip);

            SendHaptic();

            if (logState) Debug.Log($"[木桩] 钉入 {_doneCount}/{_slots.Count}");
            OnStakePlaced?.Invoke(_doneCount);

            if (_doneCount >= _slots.Count)
            {
                if (logState) Debug.Log("[木桩] 四根全部完成");
                OnAllStakesPlaced?.Invoke(_doneCount);
            }
        }

        void SendHaptic()
        {
            var player = GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics.HapticImpulsePlayer>();
            if (player != null) player.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        Transform ResolveHand()
        {
            // 优先右手柄
            var origin = FindObjectOfType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null)
            {
                var camOffset = origin.transform.Find("Camera Offset");
                if (camOffset != null)
                {
                    var r = camOffset.Find("Right Controller");
                    if (r != null) return r;
                    var l = camOffset.Find("Left Controller");
                    if (l != null) return l;
                }
            }
            return null;
        }

        void OnDrawGizmosSelected()
        {
            if (!drawDebug || _slots == null) return;
            foreach (var s in _slots)
            {
                Gizmos.color = s.done ? Color.green : Color.yellow;
                Vector3 wp = transform.TransformPoint(s.localPos);
                Gizmos.DrawWireSphere(wp, tolerance);
            }
        }
    }
}