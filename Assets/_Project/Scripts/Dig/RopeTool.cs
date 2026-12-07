using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 拉工程绳：布方第三步。把四根木桩用绳子连成闭合的探方边框。
    ///
    /// 真实考古里的作用
    ///   木桩只标出四个角，真正界定「探方范围」的是绷在桩上的工程绳。
    ///   绳子绷直之后，四边就是标准的直线，后面的刮面、记录都以此为准。
    ///
    /// 交互
    ///   按顺序连：桩0 → 桩1 → 桩2 → 桩3 → 桩0（闭合）
    ///   玩家手持绳头走到下一根桩旁边，靠近到吸附范围内时绳头会被吸过去，
    ///   这时扣扳机就把这一段固定下来。
    ///
    /// 为什么不要求玩家精确对准
    ///   四根桩分散在 5×5 米的四个角，走路 + 精确对准在 VR 里很累。
    ///   吸附范围给到 0.5 米，靠近就能连上，重点放在「围成闭合的方」这个概念上。
    /// </summary>
    public class RopeTool : MonoBehaviour
    {
        [Header("关联")]
        [Tooltip("木桩工具，用来取得四根桩的位置")]
        public StakeTool stakes;

        [Tooltip("探方根物体，用于对齐坐标")]
        public Transform trenchRoot;

        [Header("吸附")]
        [Tooltip("绳头离木桩多近会被吸附（米）")]
        public float snapRadius = 0.50f;

        [Tooltip("绳头显示位置：相对手柄的本地偏移")]
        public Vector3 handOffset = new Vector3(0f, 0.02f, 0.12f);

        [Header("绳子外观")]
        public Color ropeColor = new Color(0.92f, 0.85f, 0.55f);
        public float ropeWidth = 0.012f;
        public float ropeHeight = 0.28f;          // 绳子绷在桩上的高度（米）
        public Material ropeMaterial;

        [Header("反馈")]
        public AudioSource audioSource;
        public AudioClip connectClip;
        public float hapticAmplitude = 0.4f;
        public float hapticDuration = 0.10f;

        [Header("调试")]
        public bool drawDebug = false;
        public bool logState = true;

        // ---------- 运行时 ----------
        Transform _hand;
        InputAction _confirmAction;

        readonly List<LineRenderer> _segments = new List<LineRenderer>();
        readonly List<Vector3> _nodePositions = new List<Vector3>();

        /// <summary>已经固定下来的节点（桩的局部坐标），第一个是起点桩。</summary>
        readonly List<int> _connectedSlots = new List<int>();

        LineRenderer _liveRope;      // 从最后一个固定点到手（或吸附目标）的那段
        Transform _snapTargetMarker;
        int _snapTarget = -1;
        int _nextSlot;
        bool _active;
        bool _finished;

        /// <summary>已连好的段数。</summary>
        public int ConnectedCount => Mathf.Max(0, _connectedSlots.Count - 1);

        /// <summary>总共需要的段数（四根桩 → 四段，最后一段回到起点）。</summary>
        public int TotalSegments => 4;

        /// <summary>当前绳头正在吸附的桩序号，-1 表示没有。</summary>
        public int SnapTargetSlot => _snapTarget;

        public event Action<int> OnRopeConnected;
        public event Action<string> OnRopeFailed;
        public event Action OnRopeCompleted;

        void Awake()
        {
            BuildInputActions();
        }

        void OnDestroy()
        {
            if (_confirmAction != null)
            {
                _confirmAction.Disable();
                _confirmAction.Dispose();
                _confirmAction = null;
            }
        }

        /// <summary>
        /// 扳机确认。
        /// 扳机在罗盘阶段用于确认正北，在打桩阶段不用，
        /// 这里复用它来「固定绳头」，全程只用一个键，玩家不用记。
        /// </summary>
        void BuildInputActions()
        {
            if (_confirmAction != null) return;
            _confirmAction = new InputAction("RopeConfirm", InputActionType.Button);
            _confirmAction.AddBinding("<XRController>{RightHand}/triggerPressed");
            _confirmAction.AddBinding("<XRController>{LeftHand}/triggerPressed");
        }

        void OnEnable()
        {
            // 不在这里设 _active = true：本组件常驻运行，
            // 是否工作由布方流程的 SetPhaseActive 决定。
            _confirmAction?.Enable();
        }

        void OnDisable()
        {
            _confirmAction?.Disable();
        }

        /// <summary>由布方流程在进入 Roping 阶段时调用，重置到第一段。</summary>
        public void BeginRoping()
        {
            BuildNodes();
            ResetProgress();
        }

        /// <summary>
        /// 布方流程用它切换「本阶段是否工作」。
        /// 和 StakeTool 同理：不用 SetActive，否则构件本身不跑 Update，
        /// 已经连好的绳子也会随 GameObject 一起消失。
        /// </summary>
        public void SetPhaseActive(bool on)
        {
            _active = on;
            if (!on)
            {
                // 非拉绳阶段：把动态那段绳头藏起来，已固定的段保留（玩家要看见围好的方）
                if (_liveRope != null) _liveRope.enabled = false;
            }
            else if (_liveRope != null)
            {
                _liveRope.enabled = true;
            }
        }

        void ResetProgress()
        {
            _connectedSlots.Clear();
            _finished = false;
            _snapTarget = -1;

            foreach (var lr in _segments)
                if (lr != null) Destroy(lr.gameObject);
            _segments.Clear();

            if (_liveRope != null) { Destroy(_liveRope.gameObject); _liveRope = null; }

            if (_nodePositions.Count >= 4)
            {
                // 从 0 号桩出发
                _connectedSlots.Add(0);
                _nextSlot = 1;
                CreateLiveRope();
            }

            UpdateBeckon();

            if (logState) Debug.Log("[工程绳] 从 1 号桩开始，依次连向 2、3、4 号，最后回到 1 号");
        }

        /// <summary>
        /// 让「下一个该连的桩」闪烁提示。
        ///
        /// 玩家很难判断该连哪一根，用闪烁直接指出目标，
        /// 比文字说明直观得多；每连完一段，目标自动跳到下一根。
        /// </summary>
        void UpdateBeckon()
        {
            if (stakes == null) return;

            if (_finished || _connectedSlots.Count == 0)
            {
                stakes.SetBeckon(-1);
                return;
            }

            // 下一个目标 = 已连节点数 % 4
            // 连完 1、2、3 之后回到 0，正好闭合。
            int next = _connectedSlots.Count % 4;
            stakes.SetBeckon(next);
        }

        /// <summary>
        /// 取四个桩的世界位置。
        /// 圆柱桩高 0.6 米（scale.y=0.30），绳子绷在桩身上部。
        /// </summary>
        void BuildNodes()
        {
            _nodePositions.Clear();
            if (stakes == null) return;

            var slots = stakes.GetSlotWorldPositions();
            foreach (var p in slots)
                _nodePositions.Add(p + Vector3.up * ropeHeight);
        }

        void Update()
        {
            if (!_active || _finished) return;
            if (_nodePositions.Count < 4) return;

            UpdateSnap();
            UpdateLiveRope();
            HandleConfirm();
        }

        // ---------- 吸附 ----------

        void UpdateSnap()
        {
            if (_hand == null) _hand = ResolveHand();
            if (_hand == null) return;

            Vector3 tip = _hand.TransformPoint(handOffset);

            // 只看「下一个该连的桩」和「起点桩」（最后一段要闭合回来）
            int targetSlot = -1;
            float best = float.MaxValue;

            // 下一个目标
            int nextIdx = _connectedSlots.Count;    // 已连段数 = 下一个节点在环上的序号
            int nextSlotIndex = nextIdx % 4;

            float d1 = Vector3.Distance(tip, _nodePositions[nextSlotIndex]);
            if (d1 <= snapRadius) { best = d1; targetSlot = nextSlotIndex; }

            _snapTarget = targetSlot;
        }

        void UpdateLiveRope()
        {
            if (_liveRope == null) return;
            if (_connectedSlots.Count == 0) return;

            Vector3 from = _nodePositions[_connectedSlots[_connectedSlots.Count - 1]];

            Vector3 to;
            if (_snapTarget >= 0) to = _nodePositions[_snapTarget];
            else
            {
                to = _hand != null ? _hand.TransformPoint(handOffset) : from;
            }

            _liveRope.positionCount = 2;
            _liveRope.SetPosition(0, from);
            _liveRope.SetPosition(1, to);
            _liveRope.enabled = true;
        }

        // ---------- 确认 ----------

        void HandleConfirm()
        {
            bool pressed = (_confirmAction != null && _confirmAction.WasPressedThisFrame())
                        || KeyboardConfirm();

            if (!pressed) return;

            if (_snapTarget < 0)
            {
                FailHint("把绳头移到下一根木桩旁边（靠近会自动吸附）");
                return;
            }

            ConnectTo(_snapTarget);
        }

        static bool KeyboardConfirm()
        {
            var kb = Keyboard.current;
            return kb != null && (kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame);
        }

        void ConnectTo(int slot)
        {
            int fromSlot = _connectedSlots[_connectedSlots.Count - 1];
            Vector3 a = _nodePositions[fromSlot];
            Vector3 b = _nodePositions[slot];

            // 把 live rope 固化下来
            var lr = CreateSegment(a, b);
            _segments.Add(lr);

            _connectedSlots.Add(slot);

            if (audioSource != null && connectClip != null)
                audioSource.PlayOneShot(connectClip);

            SendHaptic();

            if (logState)
                Debug.Log($"[工程绳] 已连 {slot + 1} 号桩（{ConnectedCount}/{TotalSegments} 段）");
            OnRopeConnected?.Invoke(ConnectedCount);

            // 连完四段（回到起点）就结束
            if (_connectedSlots.Count >= 5)
            {
                FinishRope();
                return;
            }

            // 这一根连完，闪烁提示跳到下一根
            UpdateBeckon();

            // 最后一段：目标是回到起点桩
            RebuildLiveRope();
        }

        void RebuildLiveRope()
        {
            if (_liveRope != null) { Destroy(_liveRope.gameObject); _liveRope = null; }
            CreateLiveRope();
        }

        void FinishRope()
        {
            _finished = true;
            if (_liveRope != null) { Destroy(_liveRope.gameObject); _liveRope = null; }

            // 布方完成，不再需要闪烁提示
            UpdateBeckon();

            if (logState) Debug.Log("[工程绳] 四边闭合，布方完成");
            OnRopeCompleted?.Invoke();
        }

        void FailHint(string reason)
        {
            if (logState) Debug.Log($"[工程绳] {reason}");
            OnRopeFailed?.Invoke(reason);
        }

        // ---------- 渲染 ----------

        void CreateLiveRope()
        {
            var go = new GameObject("RopeLive");
            go.transform.SetParent(transform, false);

            _liveRope = go.AddComponent<LineRenderer>();
            ConfigureLine(_liveRope);
            _liveRope.startColor = new Color(ropeColor.r, ropeColor.g, ropeColor.b, 0.55f);
            _liveRope.endColor = new Color(ropeColor.r, ropeColor.g, ropeColor.b, 0.55f);
        }

        LineRenderer CreateSegment(Vector3 a, Vector3 b)
        {
            var go = new GameObject("RopeSegment");
            go.transform.SetParent(transform, false);

            var lr = go.AddComponent<LineRenderer>();
            ConfigureLine(lr);
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            return lr;
        }

        void ConfigureLine(LineRenderer lr)
        {
            lr.useWorldSpace = true;
            lr.widthMultiplier = ropeWidth;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 2;
            lr.startColor = ropeColor;
            lr.endColor = ropeColor;

            if (ropeMaterial != null) lr.material = ropeMaterial;
            else
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Unlit/Color");
                lr.material = new Material(sh) { color = ropeColor };
            }
        }

        // ---------- 辅助 ----------

        void SendHaptic()
        {
            var player = GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics.HapticImpulsePlayer>();
            if (player != null) player.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        Transform ResolveHand()
        {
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
            if (!drawDebug || _nodePositions == null) return;

            foreach (var p in _nodePositions)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(p, snapRadius);
            }

            // 已连接的段
            Gizmos.color = Color.green;
            for (int i = 1; i < _connectedSlots.Count; i++)
                Gizmos.DrawLine(_nodePositions[_connectedSlots[i - 1]],
                                _nodePositions[_connectedSlots[i]]);
        }
    }
}