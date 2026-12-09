using System.Collections;
using UnityEngine;
using Archaeology.Toolbelt;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 把 C 的径向转盘菜单接到本项目的 ToolSwitcher 上。
    ///
    /// 职责边界
    ///   本脚本只做一件事：转盘选了哪个工具 -> 调 ToolSwitcher.SetTool。
    ///   工具本身怎么启停、模型怎么显隐，全部仍由 ToolSwitcher 负责，
    ///   这里不重复实现，也不改动它的逻辑。
    ///
    /// 为什么不用 ToolSwitcher 原来的按键
    ///   原来是「按一下 X 依次循环 铲子->手铲->刷子」，盲切换不知道切到哪。
    ///   换成转盘后可以看着图标选。两者不能同时响同一个键，
    ///   所以 Awake 里把 ToolSwitcher 的键盘/手柄监听关掉。
    ///
    /// 工具对应关系
    ///   C 的枚举          本项目的 Tool
    ///   LuoyangShovel  ->  Shovel       （大铲，挖普通土）
    ///   Trowel         ->  HandShovel   （手铲，精细清理）
    ///   Brush          ->  Brush        （刷子，清浮土）
    ///   Compass        ->  不处理       （罗盘是布方流程专用的独立工具）
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class RadialMenuBridge : MonoBehaviour
    {
        [Header("要驱动的工具切换器")]
        public ToolSwitcher toolSwitcher;

        [Header("径向转盘")]
        [Tooltip("留空则自动在场景里找")]
        public ArchaeologyRadialMenu radialMenu;

        [Header("行为")]
        [Tooltip("启动时关闭 ToolSwitcher 自己的按键监听，避免和转盘抢同一个键")]
        public bool disableSwitcherInput = true;

        [Tooltip("指南针槽位被选中时怎么处理。\n" +
                 "罗盘是布方流程第①步的专用工具，这里不接管，保持当前工具不变。")]
        public bool ignoreCompassSlot = true;

        [Header("调试")]
        public bool logSwitch = true;

        void Awake()
        {
            if (toolSwitcher == null) toolSwitcher = GetComponent<ToolSwitcher>();
            if (toolSwitcher == null) toolSwitcher = FindObjectOfType<ToolSwitcher>();

            if (radialMenu == null) radialMenu = FindObjectOfType<ArchaeologyRadialMenu>(true);

            // 关掉原来的「按一下 X 循环切换」。
            // 注意只关输入，不禁用组件：ToolSwitcher 还要继续管工具的启停和模型显隐。
            if (disableSwitcherInput && toolSwitcher != null)
            {
                toolSwitcher.alsoAllowKeyboard = false;

                // 手柄按键也禁掉：把 ToolSwitcher 的 InputAction 停用。
                // 用 DisableInput 这个公开方法，避免直接碰私有字段。
                toolSwitcher.DisableHotkey();
            }

            if (radialMenu != null)
            {
                radialMenu.OnToolChanged += HandleToolChanged;
            }
            else if (logSwitch)
            {
                Debug.LogWarning("[转盘] 场景里没找到 ArchaeologyRadialMenu");
            }
        }

        /// <summary>
        /// 在 Start 里同步初始工具。
        ///
        /// 为什么不用 Awake
        ///   转盘自己的 Awake/Start 会把 CurrentTool 设成预制体里配的
        ///   initialTool（指南针），在 Awake 里同步会被它随后覆盖掉。
        ///   放到 Start 里，两者的 Awake 都已经跑完，顺序稳定。
        ///
        /// 为什么不用协程
        ///   本组件如果被挂在运行时才激活的物体上（比如手柄），
        ///   StartCoroutine 可能不会执行。Start 更可靠。
        /// </summary>
        void Start()
        {
            SyncMenuToCurrentTool();
        }

        void OnDestroy()
        {
            if (radialMenu != null) radialMenu.OnToolChanged -= HandleToolChanged;
        }

        void SyncMenuToCurrentTool()
        {
            if (radialMenu == null || toolSwitcher == null) return;

            var target = ToArchaeologyTool(toolSwitcher.current);
            if (target == null) return;

            var prop = typeof(ArchaeologyRadialMenu).GetProperty("CurrentTool");
            if (prop == null)
            {
                if (logSwitch) Debug.LogWarning("[转盘] 找不到 CurrentTool 属性，无法同步初始工具");
                return;
            }

            prop.SetValue(radialMenu, target.Value);

            if (logSwitch)
                Debug.Log($"[转盘] 初始工具同步为 {target.Value}（当前转盘值 {radialMenu.CurrentTool}）");
        }

        void HandleToolChanged(ArchaeologyToolType type)
        {
            switch (type)
            {
                case ArchaeologyToolType.LuoyangShovel:
                    Select(ToolSwitcher.Tool.Shovel, "铲子");
                    break;

                case ArchaeologyToolType.Trowel:
                    Select(ToolSwitcher.Tool.HandShovel, "手铲");
                    break;

                case ArchaeologyToolType.Brush:
                    Select(ToolSwitcher.Tool.Brush, "刷子");
                    break;

                case ArchaeologyToolType.Compass:
                    // 罗盘归布方流程管，这里不动当前工具。
                    if (!ignoreCompassSlot)
                        Select(ToolSwitcher.Tool.Shovel, "铲子（指南针槽位回退）");
                    else if (logSwitch)
                        Debug.Log("[转盘] 选中指南针，保持当前工具不变");
                    break;
            }
        }

        void Select(ToolSwitcher.Tool tool, string label)
        {
            if (toolSwitcher == null) return;
            toolSwitcher.SetTool(tool);
            if (logSwitch) Debug.Log($"[转盘] 切换到 {label}");
        }

        static ArchaeologyToolType? ToArchaeologyTool(ToolSwitcher.Tool t)
        {
            switch (t)
            {
                case ToolSwitcher.Tool.Shovel: return ArchaeologyToolType.LuoyangShovel;
                case ToolSwitcher.Tool.HandShovel: return ArchaeologyToolType.Trowel;
                case ToolSwitcher.Tool.Brush: return ArchaeologyToolType.Brush;
                default: return null;
            }
        }
    }
}