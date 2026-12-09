// rev-20a0f5
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

// rev-6fdcf6
namespace SanXingDui.Dig
{
    /// <summary>
    /// 罗盘工具：布方第一步，确定探方的正北方向。
    ///
    /// 交互
    ///   玩家把罗盘举到眼前，看到磁针指向北，按扳机确认。
    ///   （宽松判定：只要在视野里举够时间、按一次扳机就算完成，
    ///     不强求角度精确 —— VR 里对着某个方向精确瞄准很难受。）
    ///
    /// 磁针
    ///   磁针是罗盘下的一个子物体，每帧强制绕世界 Y 轴指向正北，
    ///   不跟随手柄旋转。这样玩家转动罗盘时磁针保持指北，
    ///   才是「指南针」该有的样子。
    ///
    /// 程序化模型
    ///   没有现成美术资源，这里用基础几何体拼一个罗盘：
    ///   圆盘底 + 刻度环 + 磁针（红头白尾）。之后换模型只要
    ///   把 modelRoot 换成预制体即可，逻辑不用动。
    /// </summary>
    public class CompassTool : MonoBehaviour
    {
        [Header("模型")]
        [Tooltip("罗盘模型根物体。留空则自动生成一个程序化的罗盘")]
        public Transform modelRoot;

        [Tooltip("磁针子物体。留空则自动创建。每帧会被强制指向正北")]
        public Transform needle;

        [Tooltip("罗盘挂载位置：相对本物体的本地偏移。\n" +
                 "手柄本地 +Y 是手背方向，+Z 是指尖方向；这里放在手腕前上方一点")]
        public Vector3 gripOffset = new Vector3(0f, 0.06f, 0.10f);

        [Tooltip("罗盘盘面朝向（欧拉角）。\n" +
                 "保持 0 即可：Cylinder 的轴是局部 Y，盘面本来就水平，\n" +
                 "磁针沿局部 Z 平躺在盘面上。改成 90 会让盘面竖起来、磁针变成竖直的针。")]
        public Vector3 gripEuler = Vector3.zero;

        [Tooltip("罗盘盘面直径（米）")]
        public float dialDiameter = 0.12f;

        [Header("确认判定")]
        [Tooltip("罗盘需要进入视野多久才能确认（秒）。0 表示随时可以按扳机")]
        public float minViewTime = 0.4f;

        [Tooltip("相机前向与「指向罗盘」方向的夹角小于这个值，视为在看罗盘（度）")]
        public float viewAngleThreshold = 35f;

        [Tooltip("是否也接受左手扳机。关掉则只认右手")]
        public bool allowLeftTrigger = true;

        [Header("反馈")]
        public AudioSource audioSource;
        public AudioClip confirmClip;
        public float hapticAmplitude = 0.4f;
        public float hapticDuration = 0.12f;

        [Header("调试")]
        public bool drawDebug = false;
        public bool logState = true;

        // ---------- 运行时 ----------
        Camera _cam;
        float _viewTimer;
        bool _done;
        Quaternion _needleBaseRot;
        bool _needleInited;
        InputAction _action;

        /// <summary>正北方向（世界空间，水平）。当前场景本身是正向南北，所以取 +Z。</summary>
        public Vector3 NorthDirection => Vector3.forward;

        /// <summary>确认完成事件，参数是正北方向。</summary>
        public event Action<Vector3> OnConfirmed;

        /// <summary>是否已经确认过。</summary>
        public bool IsDone => _done;

        /// <summary>罗盘是否正在被注视（供 UI 提示用）。</summary>
        public bool IsInView => _viewTimer > 0f;

        /// <summary>
        /// 现在允许确认正北吗。
        ///
        /// 由 ToolSwitcher 在切换工具时设置：选中罗盘为 true，否则 false。
        /// 只影响「扣扳机确认」这一步，不影响磁针旋转 ——
        /// 磁针任何时候都要正常指向正北。
        /// </summary>
        [System.NonSerialized] public bool canConfirm = true;

        void Awake()
        {
            if (modelRoot == null) BuildProceduralModel();

            // 在 Awake 里建好输入动作：
            // OnEnable 可能比 Start 更早执行，放到 Start 会漏掉第一次 Enable。
            BuildInputActions();
        }

        void OnEnable()
        {
            _viewTimer = 0f;
            _action?.Enable();
        }

        void OnDisable()
        {
            _action?.Disable();
        }

        void OnDestroy()
        {
            _action?.Disable();
            _action?.Dispose();
            _action = null;
        }

        /// <summary>
        /// 建一个读 XR 扳机的输入动作。
        ///
        /// 为什么不用 Gamepad.current.rightTrigger
        ///   那个是旧版 Input Manager 到 Gamepad 的映射，
        ///   在 OpenXR 下经常没被填上 —— 玩家扣了扳机，Gamepad.current 里读不到。
        ///   直接绑定 XR 控制器的原生路径最可靠，ToolSwitcher 也是这么做的。
        ///
        /// 路径
        ///   &lt;XRController&gt;{RightHand}/triggerPressed  右手食指控扳机
        ///   &lt;XRController&gt;{LeftHand}/triggerPressed   左手（作为兜底）
        /// </summary>
        void BuildInputActions()
        {
            if (_action != null) return;

            _action = new InputAction("CompassConfirm", InputActionType.Button);

            // 优先右手：罗盘握在右手，扣右手扳机最自然
            _action.AddBinding("<XRController>{RightHand}/triggerPressed");

            // 左手也允许，避免玩家下意识用左手（宽松处理，不影响教学目的）
            if (allowLeftTrigger)
                _action.AddBinding("<XRController>{LeftHand}/triggerPressed");
        }

        void Update()
        {
            UpdateNeedle();
            UpdateViewTimer();
            HandleConfirmInput();
        }

        /// <summary>
        /// 磁针永远指向世界正北。
        /// 父级（手柄）怎么转都不影响它，这才是指南针。
        /// </summary>
        void UpdateNeedle()
        {
            if (needle == null || modelRoot == null) return;

            // 全部在「盘面局部坐标系」里算，避免世界/局部转换绕晕。
            //
            // 盘面的局部轴（CompassModel 的坐标系）：
            //   局部 X = 盘面内的一个方向
            //   局部 Y = 盘面法线
            //   局部 Z = 盘面内的另一个方向
            // 磁针是 CompassModel 的子物体，细长方向沿局部 +Z。
            //
            // 目标：让磁针在盘面上转到「指向正北」。
            // 做法：把世界正北转到盘面局部空间，取它在盘面上的投影，
            // 与磁针的默认指向（局部 +Z）求夹角，然后绕局部 Y 旋转。

            // 世界正北转到盘面局部空间
            Vector3 northLocal = modelRoot.InverseTransformDirection(NorthDirection);

            // 投影到盘面平面（局部 XZ 平面，法线是局部 Y）
            Vector3 northOnDial = new Vector3(northLocal.x, 0f, northLocal.z);
            if (northOnDial.sqrMagnitude < 1e-6f)
            {
                // 盘面侧对正北时投影退化，保持不动即可
                return;
            }
            northOnDial.Normalize();

            // 磁针默认指向局部 +Z，求它转到 northOnDial 的角度
            // SignedAngle 绕局部 Y 轴（盘面法线）
            float angle = Vector3.SignedAngle(Vector3.forward, northOnDial, Vector3.up);

            // 只动局部旋转，磁针始终躺在盘面上
            needle.localRotation = Quaternion.AngleAxis(angle, Vector3.up);
        }

        void UpdateViewTimer()
        {
            if (_done) { _viewTimer = 0f; return; }

            if (_cam == null) _cam = ResolveCamera();
            if (_cam == null || modelRoot == null) { _viewTimer = 0f; return; }

            // 相机看向罗盘的夹角
            Vector3 toDial = modelRoot.position - _cam.transform.position;
            if (toDial.sqrMagnitude < 1e-6f) { _viewTimer = 0f; return; }

            float ang = Vector3.Angle(_cam.transform.forward, toDial.normalized);
            bool looking = ang <= viewAngleThreshold;

            if (looking)
                _viewTimer = Mathf.Min(_viewTimer + Time.deltaTime, Mathf.Max(minViewTime, 0.01f));
            else
                _viewTimer = 0f;
        }

        void HandleConfirmInput()
        {
            if (_done) return;

            // 必须手里拿着罗盘才能确认正北。
            // 由 ToolSwitcher 在切换工具时设置 canConfirm：
            // 选中罗盘为 true，选其他工具为 false。
            //
            // 注意只在这里拦，不动 UpdateNeedle —
            // 磁针要一直转，这样玩家不选罗盘也能看到方向。
            if (!canConfirm) return;

            if (_viewTimer < minViewTime) return;

            // 扳机确认
            if (TriggerPressed())
            {
                Confirm();
            }
        }

        bool TriggerPressed()
        {
            // 主路径：XR 控制器原生扳机
            if (_action != null && _action.WasPressedThisFrame())
                return true;

            // 兜底 1：旧输入系统的 Gamepad 映射（部分串流环境下可能仍有值）
            var gp = Gamepad.current;
            if (gp != null && gp.rightTrigger.wasPressedThisFrame) return true;

            // 兜底 2：编辑器里没有手柄时用键盘 E 调试
            var kb = Keyboard.current;
            if (kb != null && kb.eKey.wasPressedThisFrame) return true;

            return false;
        }

        /// <summary>确认定位。外部也可以直接调用。</summary>
        public void Confirm()
        {
            if (_done) return;
            _done = true;
            _viewTimer = 0f;

            if (audioSource != null && confirmClip != null)
                audioSource.PlayOneShot(confirmClip);

            SendHaptic();

            if (logState) Debug.Log("[罗盘] 已确认正北方向");
            OnConfirmed?.Invoke(NorthDirection);
        }

        void SendHaptic()
        {
            var player = GetComponentInParent<HapticImpulsePlayer>();
            if (player != null) player.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        Camera ResolveCamera()
        {
            foreach (var c in Camera.allCameras)
                if (c != null && c.enabled && c.gameObject.activeInHierarchy) return c;
            return Camera.main;
        }

        // ---------- 程序化模型 ----------

        /// <summary>
        /// 没有美术资源时拼一个罗盘：圆盘 + 外环 + 红白磁针。
        /// 全部用 Unity 内置几何体，不依赖任何资源文件。
        /// </summary>
        void BuildProceduralModel()
        {
            var root = new GameObject("CompassModel").transform;
            root.SetParent(transform, false);
            root.localPosition = gripOffset;
            root.localRotation = Quaternion.Euler(gripEuler);
            modelRoot = root;

            float r = dialDiameter * 0.5f;
            float h = 0.012f;

            // 盘面
            var dial = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            dial.name = "Dial";
            dial.transform.SetParent(root, false);
            dial.transform.localScale = new Vector3(dialDiameter, h, dialDiameter);
            DestroyCollider(dial);
            SetColor(dial, new Color(0.92f, 0.90f, 0.84f));

            // 外环
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Ring";
            ring.transform.SetParent(root, false);
            ring.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
            ring.transform.localScale = new Vector3(dialDiameter * 1.08f, h * 0.55f, dialDiameter * 1.08f);
            DestroyCollider(ring);
            SetColor(ring, new Color(0.55f, 0.45f, 0.30f));

            // 磁针：红头（北）+ 白尾（南）
            // 抬高到盘面上方，否则会被盘面挡住看不见
            var nRoot = new GameObject("Needle").transform;
            nRoot.SetParent(root, false);
            nRoot.localPosition = new Vector3(0f, h * 0.5f + 0.010f, 0f);
            needle = nRoot;

            float len = r * 0.78f;
            float w = r * 0.22f;
            float thick = Mathf.Max(0.006f, h * 0.6f);

            var north = GameObject.CreatePrimitive(PrimitiveType.Cube);
            north.name = "NeedleNorth";
            north.transform.SetParent(nRoot, false);
            north.transform.localPosition = new Vector3(0f, 0f, len * 0.5f);
            north.transform.localScale = new Vector3(w, thick, len);
            DestroyCollider(north);
            SetColor(north, new Color(0.88f, 0.12f, 0.10f));

            var south = GameObject.CreatePrimitive(PrimitiveType.Cube);
            south.name = "NeedleSouth";
            south.transform.SetParent(nRoot, false);
            south.transform.localPosition = new Vector3(0f, 0f, -len * 0.5f);
            south.transform.localScale = new Vector3(w, thick, len);
            DestroyCollider(south);
            SetColor(south, new Color(0.96f, 0.96f, 0.96f));

            // 中心轴
            var pin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pin.name = "Pin";
            pin.transform.SetParent(nRoot, false);
            pin.transform.localScale = new Vector3(r * 0.12f, 0.006f, r * 0.12f);
            DestroyCollider(pin);
            SetColor(pin, new Color(0.25f, 0.25f, 0.28f));
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        static void SetColor(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var m = new Material(Shader.Find("Standard"));
            m.color = c;
            r.sharedMaterial = m;
        }

        void OnDrawGizmosSelected()
        {
            if (!drawDebug) return;
            Vector3 p = modelRoot != null ? modelRoot.position : transform.position;
            Gizmos.color = Color.red;
            Gizmos.DrawRay(p, NorthDirection * 0.3f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(p, dialDiameter * 0.5f);
        }
    }
}