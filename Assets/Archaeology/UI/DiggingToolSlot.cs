using System;
using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.UI
{
    public enum DiggingToolId
    {
        Shovel,
        Trowel,
        Brush,
        BambooPick
    }

    public sealed class DiggingToolSlot : MonoBehaviour
    {
        public DiggingToolId toolId;
        public string displayName;
        public bool unlocked = true;
        public Button selectButton;
        public Image cardBackground;
        public Image selectedOutline;
        public GameObject lockBadge;
        public Text titleLabel;
        public Text statusLabel;
        public DiggingToolGlyph icon;

        Action<DiggingToolId> onSelected;

        public void Bind(Action<DiggingToolId> selectionHandler)
        {
            onSelected = selectionHandler;
            if (selectButton == null)
                return;

            selectButton.onClick.RemoveListener(HandleClick);
            selectButton.onClick.AddListener(HandleClick);
        }

        public void ApplyVisualState(bool selected)
        {
            if (selectButton != null)
                selectButton.interactable = unlocked;
            if (cardBackground != null)
                cardBackground.color = unlocked
                    ? (selected ? new Color(0.16f, 0.24f, 0.21f, 1f) : new Color(0.12f, 0.16f, 0.15f, 1f))
                    : new Color(0.12f, 0.13f, 0.13f, 1f);
            if (selectedOutline != null)
                selectedOutline.enabled = selected && unlocked;
            if (lockBadge != null)
                lockBadge.SetActive(!unlocked);
            if (titleLabel != null)
                titleLabel.color = unlocked ? new Color(0.94f, 0.95f, 0.91f) : new Color(0.53f, 0.56f, 0.54f);
            if (statusLabel != null)
            {
                statusLabel.text = !unlocked ? "未解锁" : selected ? "当前使用" : "可用";
                statusLabel.color = !unlocked ? new Color(0.62f, 0.65f, 0.62f) : selected ? new Color(0.95f, 0.69f, 0.37f) : new Color(0.66f, 0.77f, 0.69f);
            }
            if (icon != null)
                icon.color = !unlocked ? new Color(0.47f, 0.5f, 0.48f) : selected ? new Color(0.98f, 0.72f, 0.39f) : new Color(0.85f, 0.9f, 0.84f);
        }

        void HandleClick()
        {
            if (unlocked)
                onSelected?.Invoke(toolId);
        }

        void OnDestroy()
        {
            if (selectButton != null)
                selectButton.onClick.RemoveListener(HandleClick);
        }
    }
}
