using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.Toolbelt
{
    /// <summary>
    /// 径向转盘上的单个扇形槽位（支持已配置工具与预留空槽，选中时呈绝区零标志性明黄外扩高亮）。
    /// </summary>
    public sealed class RadialToolSlot : MonoBehaviour
    {
        [Header("Slot Data")]
        [SerializeField] bool hasTool;
        [SerializeField] ArchaeologyToolType toolType = ArchaeologyToolType.Compass;
        [SerializeField] string displayName = "空槽位";
        [SerializeField] string subtitle = "";
        [SerializeField] float centerAngleDeg;
        [SerializeField] float halfAngleDeg = 22.5f;

        [Header("UI References")]
        [SerializeField] RadialWedgeGraphic wedgeGraphic;
        [SerializeField] RadialWedgeGraphic equippedArcGraphic;
        [SerializeField] RectTransform contentRoot;
        [SerializeField] ArchaeologyToolIcon toolIcon;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] Image emptyDot;

        [Header("ZZZ Roulette Palette")]
        [SerializeField] Color populatedWedgeColor = new Color(0.032f, 0.038f, 0.050f, 0.92f);
        [SerializeField] Color emptyWedgeColor = new Color(0.022f, 0.026f, 0.036f, 0.76f);
        [SerializeField] Color hoveredWedgeColor = new Color(0.98f, 0.86f, 0.04f, 0.99f);
        [SerializeField] Color hoveredEmptyWedgeColor = new Color(0.11f, 0.13f, 0.16f, 0.90f);
        [SerializeField] Color normalIconColor = new Color(0.94f, 0.95f, 0.97f, 1f);
        [SerializeField] Color hoveredIconColor = new Color(0.02f, 0.022f, 0.028f, 1f);
        [SerializeField] Color normalIconAccent = new Color(0.92f, 0.28f, 0.22f, 1f);
        [SerializeField] Color hoveredIconAccent = new Color(0.62f, 0.12f, 0.09f, 1f);
        [SerializeField] Color equippedArcColor = new Color(0.98f, 0.86f, 0.04f, 0.96f);
        [SerializeField] float hoverPopDistance = 13f;

        Vector2 baseAnchoredPos;
        bool hasCachedBasePos;

        public bool HasTool => hasTool;
        public ArchaeologyToolType ToolType => toolType;
        public string DisplayName => displayName;
        public string Subtitle => subtitle;
        public float CenterAngleDeg => centerAngleDeg;
        public float HalfAngleDeg => halfAngleDeg;

        public void Configure(
            bool populated,
            ArchaeologyToolType type,
            string title,
            string desc,
            float centerDeg,
            float halfDeg,
            RadialWedgeGraphic wedge,
            RadialWedgeGraphic equippedArc,
            RectTransform content,
            ArchaeologyToolIcon icon,
            TMP_Text label,
            Image placeholderDot,
            Color iconAccent)
        {
            hasTool = populated;
            toolType = type;
            displayName = title;
            subtitle = desc;
            centerAngleDeg = centerDeg;
            halfAngleDeg = halfDeg;
            wedgeGraphic = wedge;
            equippedArcGraphic = equippedArc;
            contentRoot = content;
            toolIcon = icon;
            nameLabel = label;
            emptyDot = placeholderDot;
            normalIconAccent = iconAccent;

            if (toolIcon != null)
            {
                toolIcon.gameObject.SetActive(hasTool);
                toolIcon.ToolType = type;
                toolIcon.AccentColor = iconAccent;
            }

            if (nameLabel != null)
            {
                nameLabel.gameObject.SetActive(hasTool);
                nameLabel.text = displayName;
            }

            if (emptyDot != null)
                emptyDot.gameObject.SetActive(!hasTool);

            ApplyState(false, false);
        }

        public void ApplyState(bool isHovered, bool isEquipped)
        {
            if (transform is RectTransform rt)
            {
                if (!hasCachedBasePos)
                {
                    baseAnchoredPos = rt.anchoredPosition;
                    hasCachedBasePos = true;
                }

                var rad = centerAngleDeg * Mathf.Deg2Rad;
                var pop = isHovered ? hoverPopDistance : 0f;
                rt.anchoredPosition = baseAnchoredPos + new Vector2(Mathf.Cos(rad) * pop, Mathf.Sin(rad) * pop);
            }

            if (wedgeGraphic != null)
            {
                if (isHovered)
                    wedgeGraphic.color = hasTool ? hoveredWedgeColor : hoveredEmptyWedgeColor;
                else
                    wedgeGraphic.color = hasTool ? populatedWedgeColor : emptyWedgeColor;
            }

            if (equippedArcGraphic != null)
            {
                equippedArcGraphic.enabled = hasTool && isEquipped && !isHovered;
                equippedArcGraphic.color = equippedArcColor;
            }

            if (toolIcon != null)
            {
                if (toolIcon.gameObject.activeSelf != hasTool)
                    toolIcon.gameObject.SetActive(hasTool);
                if (hasTool)
                {
                    toolIcon.ToolType = toolType;
                    toolIcon.color = isHovered ? hoveredIconColor : normalIconColor;
                    toolIcon.AccentColor = isHovered ? hoveredIconAccent : normalIconAccent;
                }
            }

            if (nameLabel != null)
            {
                if (nameLabel.gameObject.activeSelf != hasTool)
                    nameLabel.gameObject.SetActive(hasTool);
                if (hasTool)
                {
                    nameLabel.text = displayName;
                    nameLabel.color = isHovered ? hoveredIconColor : normalIconColor;
                }
            }

            if (emptyDot != null)
            {
                if (emptyDot.gameObject.activeSelf != !hasTool)
                    emptyDot.gameObject.SetActive(!hasTool);
                if (!hasTool)
                {
                    emptyDot.color = isHovered
                        ? new Color(0.65f, 0.68f, 0.72f, 0.85f)
                        : new Color(0.32f, 0.35f, 0.40f, 0.55f);
                }
            }
        }
    }
}
