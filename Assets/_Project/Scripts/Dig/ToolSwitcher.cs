using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 工具切换：铲子 / 刷子在同一个物体上互斥启用。
    ///
    /// 为什么互斥
    ///   两套工具都会响应手柄移动。如果同时启用，
    ///   推一下会既削土又刷浮土，行为混乱。
    ///
    /// 视觉模型
    ///   一把铲子通常由多个子物体组成（杆 + 铲头），
    ///   所以用数组管理，切换时整组一起显示/隐藏。
    ///   之前只填了杆，导致切到刷子后铲头还留在场景里。
    /// </summary>
    public class ToolSwitcher : MonoBehaviour
    {
        public enum Tool { Shovel, Brush }

        [Header("要切换的组件")]
        public ShovelBlade shovel;
        public BrushTool brush;

        [Header("铲子的视觉模型（可多个：杆、铲头……）")]
        public Transform[] shovelVisuals;

        [Header("刷子的视觉模型（可多个：柄、刷毛……）")]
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
            if (Input.GetKeyDown(switchKey)) Toggle();
        }

        public void Toggle()
        {
            current = (current == Tool.Shovel) ? Tool.Brush : Tool.Shovel;
            Apply();
        }

        public void SetTool(Tool t)
        {
            if (current == t) return;
            current = t;
            Apply();
        }

        void Apply()
        {
            bool shovelOn = current == Tool.Shovel;

            if (shovel != null) shovel.enabled = shovelOn;
            if (brush != null) brush.enabled = !shovelOn;

            SetGroupActive(shovelVisuals, shovelOn);
            SetGroupActive(brushVisuals, !shovelOn);

            if (logSwitch)
                Debug.Log($"[ToolSwitcher] 当前工具 = {(shovelOn ? "铲子" : "刷子")}");
        }

        void SetGroupActive(Transform[] group, bool active)
        {
            if (group == null) return;
            for (int i = 0; i < group.Length; i++)
            {
                if (group[i] == null) continue;

                // 从元素一路往上，把到本组件所在物体（不含）之前的所有父级
                // 一起置为相同的 active 状态。
                // 必须这样：BrushVisual 这个容器本身是关着的，
                // 只 SetActive(true) 它的子物体 Handle/Bristle 是没用的，
                // 父级还关着，子物体照样不渲染。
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
