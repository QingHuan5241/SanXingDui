using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 工具切换：铲子 / 手铲 / 刷子，同一时间只启用一个。
    ///
    /// 三把工具的分工
    ///   铲子   ShovelBlade(targetSoil=Normal)  挖普通土，碰到保护土会被挡住
    ///   手铲   ShovelBlade(targetSoil=Loose)   只铲文物周围那圈保护土
    ///   刷子   BrushTool                        碰到浮土直接清除
    ///
    /// 为什么互斥
    ///   三把工具都响应手柄移动。同时启用会一次触发多个效果，行为混乱。
    ///
    /// 视觉模型
    ///   每把工具通常由多个子物体组成（杆、头），所以用数组管理，
    ///   切换时整组一起显示/隐藏，并一并处理父级容器。
    /// </summary>
    public class ToolSwitcher : MonoBehaviour
    {
        public enum Tool { Shovel, HandShovel, Brush }

        [Header("要切换的组件")]
        public ShovelBlade shovel;

        [Tooltip("手铲：和铲子同一套逻辑，只是 targetSoil = Loose")]
        public ShovelBlade handShovel;

        public BrushTool brush;

        [Header("铲子的视觉模型")]
        public Transform[] shovelVisuals;

        [Header("手铲的视觉模型")]
        public Transform[] handShovelVisuals;

        [Header("刷子的视觉模型")]
        public Transform[] brushVisuals;

        [Header("当前工具")]
        public Tool current = Tool.Shovel;

        [Header("切换按键")]
        public KeyCode switchKey = KeyCode.Tab;

        [Header("提示")]
        public bool logSwitch = true;

        void Awake()
        {
            if (shovel == null) shovel = GetComponent<ShovelBlade>();
            if (brush == null) brush = GetComponent<BrushTool>();
            Apply();
        }

        void Update()
        {
            if (Input.GetKeyDown(switchKey)) Next();
        }

        /// <summary>按 铲子 -> 手铲 -> 刷子 -> 铲子 循环。</summary>
        public void Next()
        {
            switch (current)
            {
                case Tool.Shovel: current = Tool.HandShovel; break;
                case Tool.HandShovel: current = Tool.Brush; break;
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

        bool _applied;

        void Apply()
        {
            _applied = true;

            bool shovelOn = current == Tool.Shovel;
            bool handOn = current == Tool.HandShovel;
            bool brushOn = current == Tool.Brush;

            if (shovel != null) shovel.enabled = shovelOn;
            if (handShovel != null) handShovel.enabled = handOn;
            if (brush != null) brush.enabled = brushOn;

            SetGroupActive(shovelVisuals, shovelOn);
            SetGroupActive(handShovelVisuals, handOn);
            SetGroupActive(brushVisuals, brushOn);

            if (logSwitch)
                Debug.Log($"[ToolSwitcher] 当前工具 = {NameOf(current)}");
        }

        static string NameOf(Tool t)
        {
            switch (t)
            {
                case Tool.Shovel: return "铲子";
                case Tool.HandShovel: return "手铲";
                default: return "刷子";
            }
        }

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
