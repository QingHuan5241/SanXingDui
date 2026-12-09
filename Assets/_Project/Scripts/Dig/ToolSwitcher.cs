using UnityEngine;
using UnityEngine.InputSystem;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 工具切换：铲子 / 手铲 / 刷子，同一时间只启用一个。
    ///
    /// 分工
    ///   铲子   ShovelBlade  铲面 0.30 x 0.26，挖普通土和保护土
    ///   手铲   ShovelBlade  铲面 0.15 x 0.13（一半），同样挖两种土，适合精细清理
    ///   刷子   BrushTool    只处理浮土
    ///
    /// 两把铲子是同一个组件，区别只在铲面尺寸和模型。
    /// 保护土只是颜色不同的土，谁都能铲；铲到时仍会弹「发现文物」提示。
    /// 真正只归刷子的是浮土（Artifact/Overburden 那层）。
    ///
    /// 为什么互斥
    ///   三把工具都响应手柄移动。同时启用会一次触发多个效果，行为混乱。
    /// </summary>
    public class ToolSwitcher : MonoBehaviour
    {
        public enum Tool
        {
            Shovel,       // 大铲，挖土
            HandShovel,   // 手铲，精细清理
            Brush,        // 刷子，清浮土
            Compass,      // 罗盘，只用来确认正北，不参与挖掘
            None          // 空手：不拿任何工具
        }

        [Header("要切换的组件")]
        public ShovelBlade shovel;

        [Tooltip("手铲：同一个组件，铲面尺寸是铲子的一半")]
        public ShovelBlade handShovel;

        public BrushTool brush;

        [Tooltip("罗盘。选中它时手里只有罗盘，铲子和刷子全部停用。")]
        public CompassTool compass;

        [Header("铲子的视觉模型")]
        public Transform[] shovelVisuals;

        [Header("手铲的视觉模型")]
        public Transform[] handShovelVisuals;

        [Header("刷子的视觉模型")]
        public Transform[] brushVisuals;

        [Tooltip("罗盘的视觉模型（通常是 CompassTool 物体本身）")]
        public Transform[] compassVisuals;

        [Header("当前工具")]
        public Tool current = Tool.Shovel;

        [Header("切换按键")]
        [Tooltip("手柄上的切换键。默认左手柄 X（Quest 2 左边那个方键）。\n" +
                 "可选：左 X / 左 Y / 右 A / 右 B / 左扳机 / 右扳机")]
        public SwitchButton switchButton = SwitchButton.LeftPrimary;

        [Tooltip("同时保留键盘 Tab 切换，方便编辑器里不带头显调试")]
        public bool alsoAllowKeyboard = true;

        public KeyCode keyboardFallbackKey = KeyCode.Tab;

        public enum SwitchButton
        {
            LeftPrimary = 0,    // 左手柄 X（新版 Quest）/ 部分设备是 Y
            LeftSecondary = 1,  // 左手柄 Y
            RightPrimary = 2,   // 右手柄 A
            RightSecondary = 3, // 右手柄 B
            LeftTrigger = 4,
            RightTrigger = 5,
        }

        [Header("提示")]
        public bool logSwitch = true;

        void Awake()
        {
            if (shovel == null) shovel = GetComponent<ShovelBlade>();
            if (brush == null) brush = GetComponent<BrushTool>();
            Apply();
        }

        void OnEnable()
        {
            BuildInputActions();
            _action?.Enable();
        }

        void OnDisable()
        {
            _action?.Disable();
        }

        void OnDestroy()
        {
            _action?.Dispose();
            _action = null;
        }

        InputAction _action;

        /// <summary>
        /// 在代码里直接建一个「手柄按钮」输入动作。
        ///
        /// 为什么不用 .inputactions 资源
        ///   工程里虽然装了 Input System，但场景没有引用任何 .inputactions，
        ///   InputActionManager 里也没有绑定。
        ///   在这里用 InputAction.AddBinding 直接写路径最省事，
        ///   不需要额外的资源文件，也不会因为资源丢失而失效。
        ///
        /// 路径说明（OpenXR / Quest 2）
        ///   &lt;XRController&gt;{LeftHand}/primaryButton   左手 X（部分设备 Y）
        ///   &lt;XRController&gt;{LeftHand}/secondaryButton 左手 Y
        ///   &lt;XRController&gt;{RightHand}/primaryButton  右手 A
        ///   &lt;XRController&gt;{RightHand}/secondaryButton 右手 B
        /// </summary>
        void BuildInputActions()
        {
            _action?.Dispose();
            _action = new InputAction("SwitchTool", InputActionType.Button);

            switch (switchButton)
            {
                case SwitchButton.LeftPrimary:
                    _action.AddBinding("<XRController>{LeftHand}/primaryButton");
                    break;
                case SwitchButton.LeftSecondary:
                    _action.AddBinding("<XRController>{LeftHand}/secondaryButton");
                    break;
                case SwitchButton.RightPrimary:
                    _action.AddBinding("<XRController>{RightHand}/primaryButton");
                    break;
                case SwitchButton.RightSecondary:
                    _action.AddBinding("<XRController>{RightHand}/secondaryButton");
                    break;
                case SwitchButton.LeftTrigger:
                    _action.AddBinding("<XRController>{LeftHand}/triggerPressed");
                    break;
                case SwitchButton.RightTrigger:
                    _action.AddBinding("<XRController>{RightHand}/triggerPressed");
                    break;
            }

            _action.performed += OnSwitchPressed;
        }

        void OnSwitchPressed(InputAction.CallbackContext ctx) => Next();

        /// <summary>
        /// 停用本组件的按键监听（手柄快捷键 + 键盘 Tab）。
        ///
        /// 用途
        ///   改用径向转盘选工具后，转盘和这里的快捷键会抢同一个键，
        ///   由 RadialMenuBridge 在启动时调用一次关掉快捷键。
        ///   只关输入，不禁用组件 —— 工具的启停和模型显隐仍由本组件负责。
        /// </summary>
        public void DisableHotkey()
        {
            _hotkeyDisabled = true;
            _action?.Disable();
        }

        /// <summary>重新启用按键监听。</summary>
        public void EnableHotkey()
        {
            _hotkeyDisabled = false;
            _action?.Enable();
        }

        bool _hotkeyDisabled;

        void Update()
        {
            if (_hotkeyDisabled) return;
            if (alsoAllowKeyboard && Input.GetKeyDown(keyboardFallbackKey)) Next();
        }

        /// <summary>按 铲子 -> 手铲 -> 刷子 -> 罗盘 -> 空手 -> 铲子 循环。</summary>
        public void Next()
        {
            switch (current)
            {
                case Tool.Shovel: current = Tool.HandShovel; break;
                case Tool.HandShovel: current = Tool.Brush; break;
                case Tool.Brush: current = Tool.Compass; break;
                case Tool.Compass: current = Tool.None; break;
                default: current = Tool.Shovel; break;
            }
            Apply();
        }

        public void SetTool(Tool t)
        {
            if (current == t && _applied) return;
            current = t;
            Apply();
        }

        /// <summary>
        /// 布方阶段锁定：只允许手里拿罗盘或空手。
        ///
        /// 打桩、拉绳期间不允许掏挖掘工具，但罗盘可以随时拿出来看，
        /// 所以这里把当前工具收拢到允许的范围内，而不是简单禁用组件。
        /// </summary>
        public void ForceCompassOrEmpty()
        {
            if (current == Tool.Compass || current == Tool.None) return;
            SetTool(Tool.None);
        }

        bool _applied;

        void Apply()
        {
            _applied = true;

            bool shovelOn = current == Tool.Shovel;
            bool handOn = current == Tool.HandShovel;
            bool brushOn = current == Tool.Brush;
            bool compassOn = current == Tool.Compass;

            // 挖掘类工具：只有选中的那个启用。
            // 选罗盘或空手时三个全部禁用 —— 罗盘不能挖土，
            // 空手自然也不能有任何挖掘行为。
            if (shovel != null) shovel.enabled = shovelOn;
            if (handShovel != null) handShovel.enabled = handOn;
            if (brush != null) brush.enabled = brushOn;

            // 罗盘组件始终保持启用，磁针才能一直跟着世界正北转。
            // 能不能「确认正北」由 canConfirm 单独控制，
            // 不要把 enabled 和选中状态绑在一起 ——
            // 那样没选罗盘时整个组件停摆，磁针就不转了。
            if (compass != null)
            {
                compass.enabled = true;
                compass.canConfirm = compassOn;
            }

            SetGroupActive(shovelVisuals, shovelOn);
            SetGroupActive(handShovelVisuals, handOn);
            SetGroupActive(brushVisuals, brushOn);

            // 罗盘模型跟随选中状态显隐：
            //   选罗盘 -> 只看到罗盘
            //   选其他 -> 罗盘藏起来，看到的是铲子 / 手铲 / 刷子
            //
            // 必须互斥：两者同时出现在手上时，铲杆会穿过罗盘盘面。
            //
            // 注意关的是罗盘的「模型子物体」（modelRoot），不是 CompassTool 本体。
            // 本体一旦被 SetActive(false)，组件就停止运行，磁针不再更新。
            // 关模型则不影响组件，磁针始终跟着世界正北转，重新选中罗盘时立刻是正确方向。
            SetGroupActive(GetCompassModelVisuals(), compassOn);

            if (logSwitch)
                Debug.Log($"[ToolSwitcher] 当前工具 = {NameOf(current)}");
        }

        /// <summary>当前手里拿的是不是罗盘。</summary>
        public bool IsHoldingCompass => current == Tool.Compass;

        /// <summary>是不是空手。</summary>
        public bool IsEmptyHanded => current == Tool.None;

        static string NameOf(Tool t)
        {
            switch (t)
            {
                case Tool.Shovel: return "铲子";
                case Tool.HandShovel: return "手铲";
                case Tool.Brush: return "刷子";
                case Tool.Compass: return "罗盘";
                default: return "空手";
            }
        }

        /// <summary>
        /// 罗盘要切显隐的那个物体：优先用 CompassTool 的 modelRoot（模型子物体）。
        ///
        /// 为什么不用 compassVisuals 里配的 CompassTool 本体
        ///   本体是挂 CompassTool 组件的物体。把它 SetActive(false) 会让组件停止运行，
        ///   磁针就不转了。关它的模型子物体则不影响组件，
        ///   磁针一直在后台跟着世界正北更新，重新拿出来时方向就是对的。
        /// </summary>
        Transform[] GetCompassModelVisuals()
        {
            if (compass != null && compass.modelRoot != null)
                _compassModelCache = new[] { compass.modelRoot };

            if (_compassModelCache != null) return _compassModelCache;

            // 兜底：用面板上配的（可能是本体，但至少不会完全不显示）
            return compassVisuals;
        }

        Transform[] _compassModelCache;

        void SetGroupActive(Transform[] group, bool active)
        {
            if (group == null) return;
            for (int i = 0; i < group.Length; i++)
            {
                if (group[i] == null) continue;

                // 从元素一路往上，把到本组件所在物体（不含）之前的所有父级
                // 一起置为相同的 active 状态。
                // 必须这样：容器本身是关着的，只开它的子物体是没用的。
                Transform t = group[i];
                while (t != null && t != transform)
                {
                    if (t.gameObject.activeSelf != active) t.gameObject.SetActive(active);
                    t = t.parent;
                }
            }
        }
    }
}