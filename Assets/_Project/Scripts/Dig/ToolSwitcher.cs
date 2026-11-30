using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 工具切换：铲子 / 刷子在同一个物体上互斥启用。
    ///
    /// 为什么互斥
    ///   两套工具都会响应手柄移动。如果同时启用，
    ///   推一下会既削土又刷浮土，行为混乱。
    ///   真实考古也不会同时拿两把工具。
    ///
    /// 操作
    ///   默认按键：键盘 B 切换（桌面测试），VR 里可挂到手柄按钮。
    /// </summary>
    public class ToolSwitcher : MonoBehaviour
    {
        public enum Tool { Shovel, Brush }

        [Header("要切换的组件")]
        public ShovelBlade shovel;
        public BrushTool brush;

        [Tooltip("铲子的视觉模型。切换时隐藏")]
        public Transform shovelVisual;

        [Tooltip("刷子的视觉模型。切换时显示")]
        public Transform brushVisual;

        [Header("当前工具")]
        public Tool current = Tool.Shovel;

        [Header("切换按键（桌面测试）")]
        public KeyCode switchKey = KeyCode.Tab;

        [Header("提示")]
        [Tooltip("切换时是否打日志")]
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
            bool brushOn = current == Tool.Brush;

            if (shovel != null) shovel.enabled = shovelOn;
            if (brush != null) brush.enabled = brushOn;

            if (shovelVisual != null) shovelVisual.gameObject.SetActive(shovelOn);
            if (brushVisual != null) brushVisual.gameObject.SetActive(brushOn);

            if (logSwitch)
                Debug.Log($"[ToolSwitcher] 当前工具 = {(shovelOn ? "铲子" : "刷子")}");
        }
    }
}
