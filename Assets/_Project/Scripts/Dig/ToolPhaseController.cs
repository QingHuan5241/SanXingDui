using UnityEngine;
using Archaeology.Toolbelt;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 按布方阶段控制「转盘菜单能不能用」和「手里能拿什么」。
    ///
    /// 规则
    ///   Idle / Compass / Completed（挖掘阶段）
    ///       —— 转盘可用，五个槽位都能选：铲子、手铲、刷子、罗盘、空手
    ///   Staking / Roping（打桩 / 拉绳）
    ///       —— 转盘隐藏，手里只能拿罗盘或空手
    ///
    /// 为什么打桩拉绳要隐藏转盘
    ///   这两个阶段的工作是把木桩钉进四角、再把工程绳按顺序连起来，
    ///   玩家需要专心做手上的事。此时还能切铲子会让流程变得混乱
    ///   （比如打着桩突然掏出铲子挖地）。
    ///   但罗盘例外：玩家随时可能要再确认一次方向，
    ///   所以这两个阶段允许掏出罗盘，只是不能拿挖掘工具。
    ///
    /// 为什么罗盘不放在 ToolSwitcher 里当普通工具
    ///   罗盘有自己的一套交互（举到眼前看磁针、扣扳机确认正北），
    ///   和铲子刷子那种「拿起来就能用」的工具不同。
    ///   这里只负责显隐和启用开关，罗盘内部逻辑完全不动。
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class ToolPhaseController : MonoBehaviour
    {
        [Header("关联")]
        public TrenchLayoutFlow flow;
        public ToolSwitcher toolSwitcher;
        public ArchaeologyRadialMenu radialMenu;

        [Header("行为")]
        [Tooltip("打桩、拉绳阶段隐藏转盘菜单")]
        public bool hideMenuDuringLayout = true;

        [Tooltip("打桩、拉绳阶段，如果玩家手里拿着挖掘工具，自动收起来（变成空手）")]
        public bool forceEmptyHandDuringLayout = true;

        [Header("调试")]
        public bool logState = true;

        TrenchLayoutFlow.Phase _lastPhase;
        bool _initialized;

        void Awake()
        {
            if (flow == null) flow = FindObjectOfType<TrenchLayoutFlow>();
            if (toolSwitcher == null) toolSwitcher = FindObjectOfType<ToolSwitcher>();
            if (radialMenu == null) radialMenu = FindObjectOfType<ArchaeologyRadialMenu>(true);
        }

        void Start()
        {
            Apply(true);
        }

        void Update()
        {
            if (flow == null) return;

            // 阶段变了才重新应用，不用每帧折腾
            if (!_initialized || flow.CurrentPhase != _lastPhase)
                Apply(false);
        }

        void Apply(bool initial)
        {
            if (flow == null || toolSwitcher == null) return;

            var phase = flow.CurrentPhase;
            _lastPhase = phase;
            _initialized = true;

            bool layoutPhase = phase == TrenchLayoutFlow.Phase.Staking
                            || phase == TrenchLayoutFlow.Phase.Roping;

            // ---------- 转盘显隐 ----------
            //
            // 用 SetActive 关掉整个转盘物体风险较大：
            // 它会从场景树里移除，Canvas 和输入动作都要重建一次，
            // 重新打开时可能出现「转盘能看见但点不动」的情况。
            // 这里改成只关组件：物体还在，只是 Update 不跑、输入解绑，
            // 重新启用时 OnEnable 会原样把输入绑回来。
            if (radialMenu != null && hideMenuDuringLayout)
            {
                bool wantEnabled = !layoutPhase;
                if (radialMenu.enabled != wantEnabled)
                {
                    radialMenu.enabled = wantEnabled;

                    // 禁用前如果转盘正开着，先让它收起来，
                    // 否则会僵在画面上（Update 停了，收合动画不跑）。
                    if (!wantEnabled)
                    {
                        var wheelRoot = typeof(ArchaeologyRadialMenu)
                            .GetField("wheelRoot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                            ?.GetValue(radialMenu) as Transform;
                        if (wheelRoot != null) wheelRoot.gameObject.SetActive(false);
                    }
                }
            }

            // ---------- 手里拿什么 ----------
            if (layoutPhase && forceEmptyHandDuringLayout)
                toolSwitcher.ForceCompassOrEmpty();

            if (logState)
                Debug.Log($"[阶段工具] {phase} -> 转盘{(layoutPhase && hideMenuDuringLayout ? "隐藏" : "可用")}，" +
                          $"当前工具={toolSwitcher.current}");
        }

        /// <summary>
        /// 当前阶段能不能用转盘。供其他脚本查询。
        /// </summary>
        public bool MenuAvailable
        {
            get
            {
                if (flow == null) return true;
                var p = flow.CurrentPhase;
                return !(p == TrenchLayoutFlow.Phase.Staking || p == TrenchLayoutFlow.Phase.Roping);
            }
        }

        /// <summary>
        /// 当前阶段能不能取用挖掘工具（铲子/手铲/刷子）。
        /// </summary>
        public bool DigToolsAvailable => MenuAvailable;
    }
}