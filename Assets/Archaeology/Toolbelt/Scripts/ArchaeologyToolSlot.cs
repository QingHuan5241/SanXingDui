using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.Toolbelt
{
    /// <summary>
    /// 工具栏中的单个工具槽位（支持选中高亮、点击切换与可扩展展示）。
    /// </summary>
    public sealed class ArchaeologyToolSlot : MonoBehaviour
    {
        [Header("Tool Data")]
        [SerializeField] ArchaeologyToolType toolType = ArchaeologyToolType.Compass;
        [SerializeField] string displayName = "指南针";
        [SerializeField] string subtitle = "方位探测";

        [Header("UI References")]
        [SerializeField] Button selectButton;
        [SerializeField] Image cardBackground;
        [SerializeField] Image selectedFrame;
        [SerializeField] Image activeIndicatorBar;
        [SerializeField] ArchaeologyToolIcon toolIcon;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] TMP_Text subtitleLabel;
        [SerializeField] TMP_Text badgeLabel;

        [Header("Visual Style")]
        [SerializeField] Color normalBgColor = new Color(0.11f, 0.15f, 0.14f, 0.94f);
        [SerializeField] Color selectedBgColor = new Color(0.16f, 0.24f, 0.21f, 0.98f);
        [SerializeField] Color normalIconColor = new Color(0.78f, 0.84f, 0.80f, 1f);
        [SerializeField] Color selectedIconColor = new Color(0.96f, 0.76f, 0.42f, 1f);
        [SerializeField] Color normalTitleColor = new Color(0.88f, 0.91f, 0.88f, 1f);
        [SerializeField] Color selectedTitleColor = new Color(1.0f, 0.96f, 0.86f, 1f);
        [SerializeField] Color selectedAccentColor = new Color(0.92f, 0.67f, 0.30f, 1f);
        [SerializeField] Color normalFrameColor = new Color(0.24f, 0.32f, 0.29f, 0.85f);
        [SerializeField] Color normalSubtitleColor = new Color(0.62f, 0.72f, 0.67f, 1f);
        [SerializeField] float selectedScale = 1.03f;

        Action<ArchaeologyToolSlot> onClicked;

        public ArchaeologyToolType ToolType => toolType;
        public string DisplayName => displayName;
        public string Subtitle => subtitle;

        public void ConfigureReferences(
            ArchaeologyToolType type,
            string title,
            string desc,
            Button button,
            Image bg,
            Image frame,
            Image indicatorBar,
            ArchaeologyToolIcon icon,
            TMP_Text titleText,
            TMP_Text descText,
            TMP_Text stateBadge)
        {
            toolType = type;
            displayName = title;
            subtitle = desc;
            selectButton = button;
            cardBackground = bg;
            selectedFrame = frame;
            activeIndicatorBar = indicatorBar;
            toolIcon = icon;
            nameLabel = titleText;
            subtitleLabel = descText;
            badgeLabel = stateBadge;

            if (toolIcon != null)
                toolIcon.ToolType = type;
            if (nameLabel != null)
                nameLabel.text = displayName;
            if (subtitleLabel != null)
                subtitleLabel.text = subtitle;
        }

        public void Bind(Action<ArchaeologyToolSlot> clickHandler)
        {
            onClicked = clickHandler;
            if (selectButton == null)
                return;

            selectButton.onClick.RemoveListener(HandleClick);
            selectButton.onClick.AddListener(HandleClick);
        }

        public void SetSelected(bool isSelected)
        {
            if (cardBackground != null)
                cardBackground.color = isSelected ? selectedBgColor : normalBgColor;

            if (selectedFrame != null)
            {
                selectedFrame.enabled = true;
                selectedFrame.color = isSelected ? selectedAccentColor : normalFrameColor;
            }

            if (activeIndicatorBar != null)
                activeIndicatorBar.enabled = isSelected;

            if (toolIcon != null)
            {
                toolIcon.ToolType = toolType;
                toolIcon.color = isSelected ? selectedIconColor : normalIconColor;
            }

            if (nameLabel != null)
            {
                nameLabel.text = displayName;
                nameLabel.color = isSelected ? selectedTitleColor : normalTitleColor;
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = subtitle;
                subtitleLabel.color = isSelected ? selectedAccentColor : normalSubtitleColor;
            }

            if (badgeLabel != null)
            {
                badgeLabel.text = isSelected ? "已装备" : "待命";
                badgeLabel.color = isSelected ? selectedAccentColor : normalSubtitleColor;
            }

            transform.localScale = Vector3.one * (isSelected ? selectedScale : 1f);
        }

        void HandleClick()
        {
            onClicked?.Invoke(this);
        }

        void OnDestroy()
        {
            if (selectButton != null)
                selectButton.onClick.RemoveListener(HandleClick);
        }
    }
}
