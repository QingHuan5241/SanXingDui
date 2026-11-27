using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 一个现成的工具定义，挂在铲子物体上就能用。
    /// C 的工具栏可以直接实例化它，也可以自己实现 IToolBehaviour。
    /// </summary>
    public class ToolDefinition : MonoBehaviour, IToolBehaviour
    {
        [Header("类型")]
        public ToolKind kind = ToolKind.Shovel;

        [Header("挖掘参数")]
        [Tooltip("作用半径（米）。铁锹 0.12，手铲 0.06，刷子 0.03")]
        public float radius = 0.12f;

        [Tooltip("每移动 1 米的切削深度。铁锹 0.35，手铲 0.15，刷子 0.05")]
        public float digStrength = 0.35f;

        [Tooltip("是否允许刮平")]
        public bool canScrape = false;

        [Header("铲刃位置")]
        [Tooltip("尖端相对本物体的局部偏移")]
        public Vector3 tipLocalOffset = new Vector3(0f, 0f, 0.35f);

        public ToolKind Kind => kind;
        public float Radius => radius;
        public float DigStrength => digStrength;
        public bool CanScrape => canScrape;
        public Vector3 TipLocalOffset => tipLocalOffset;

        /// <summary>按类型套一组推荐参数，省去手填。</summary>
        [ContextMenu("套用该类型的推荐参数")]
        public void ApplyDefaults()
        {
            switch (kind)
            {
                case ToolKind.Shovel:
                    radius = 0.12f; digStrength = 0.35f; canScrape = false;
                    tipLocalOffset = new Vector3(0f, 0f, 0.35f);
                    break;
                case ToolKind.Trowel:
                    radius = 0.06f; digStrength = 0.15f; canScrape = true;
                    tipLocalOffset = new Vector3(0f, 0f, 0.18f);
                    break;
                case ToolKind.Brush:
                    radius = 0.03f; digStrength = 0.05f; canScrape = true;
                    tipLocalOffset = new Vector3(0f, 0f, 0.12f);
                    break;
                case ToolKind.Pick:
                    radius = 0.02f; digStrength = 0.04f; canScrape = true;
                    tipLocalOffset = new Vector3(0f, 0f, 0.10f);
                    break;
            }
        }
    }
}
