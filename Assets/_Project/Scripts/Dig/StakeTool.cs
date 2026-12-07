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

        [Tooltip("按住侧键（Grip/中指键）多久算钉入（秒）")]
        public float holdDuration = 0.25f;

        [Tooltip("是否也接受左手侧键")]
        public bool allowLeftGrip = true;

        [Tooltip("失败提示的冷却时间（秒），避免连按刷屏")]
        public float failHintCooldown = 2f;

        [Header("反馈")]
        public AudioSource audioSource;
        public AudioClip stakeClip;
        public float hapticAmplitude = 0.5f;
        public float hapticDuration = 0.15f;

        [Header("虚影呼吸")]
        public float pulseSpeed = 2.2f;
        public float pulseMinAlpha = 0.18f;
        public float pulseMaxAlpha = 0.45f;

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
            trenchSize = Mathf.Max(0.5f, size);
            slotLocalPositions = null;   // 强制重算四角
            EnsureSlots();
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
            if (!_active) return;

            UpdatePulse();
            DetectGripHold();
        }

        // ---------- 桩位与模型 ----------

        void EnsureSlots()
        {
            if (_slots.Count > 0 && slotLocalPositions != null) return;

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

        static Material MakeStakeMaterial()
        {
            var sh = Shader.Find("Standard");
            var m = new Material(sh) { name = "StakeMat" };
            m.color = new Color(0.55f, 0.40f, 0.24f);   // 木头色
            return m;
        }

        // ---------- 呼吸发光 ----------

        void UpdatePulse()
        {
            _pulse += Time.deltaTime * pulseSpeed;
            float t = (Mathf.Sin(_pulse) + 1f) * 0.5f;
            float a = Mathf.Lerp(pulseMinAlpha, pulseMaxAlpha, t);

            foreach (var s in _slots)
            {
                if (s.done || s.ghostRenderers == null) continue;
                foreach (var r in s.ghostRenderers)
                {
                    if (r == null || r.sharedMaterial == null) continue;
                    var c = r.sharedMaterial.color;
                    c.a = a;
                    r.sharedMaterial.color = c;
                }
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

            bool held = _gripAction.IsPressed() || KeyboardGripHeld();

            if (!held)
            {
                _gripHoldTime = 0f;
                return;
            }

            if (_hand == null) _hand = ResolveHand();
            if (_hand == null) return;

            // 找到离手最近、且还没钉的桩位
            Vector3 handLocal = transform.InverseTransformPoint(_hand.position);
            Slot best = null;
            float bestDist = float.MaxValue;

            foreach (var s in _slots)
            {
                if (s.done) continue;
                Vector3 d = s.localPos - handLocal;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist < bestDist) { bestDist = dist; best = s; }
            }

            if (best == null) return;

            if (bestDist > tolerance)
            {
                // 按住了但离桩太远：累计一会儿再提示，避免刚按下就喊
                _gripHoldTime += Time.deltaTime;
                if (_gripHoldTime > holdDuration)
                    FailHint($"离木桩还差 {(bestDist - tolerance):F1} 米，走近一点");
                return;
            }

            // 位置对了，开始计时
            _gripHoldTime += Time.deltaTime;
            if (_gripHoldTime >= holdDuration)
            {
                _gripHoldTime = 0f;
                PlaceStake(best);
            }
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