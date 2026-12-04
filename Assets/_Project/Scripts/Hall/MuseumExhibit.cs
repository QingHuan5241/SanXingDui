using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ArchaeologyMuseum
{
    [RequireComponent(typeof(Collider))]
    public sealed class MuseumExhibit : MonoBehaviour
    {
        [SerializeField] MuseumExhibitData data;
        [SerializeField] string zoneId = "MainGallery";
        [SerializeField] Renderer highlightRenderer;
        [SerializeField] MuseumDisplayCaseCover protectiveCover;
        [SerializeField] Color idleColor = new Color(0.22f, 0.5f, 0.72f);
        [SerializeField] Color hoverColor = new Color(0.95f, 0.72f, 0.25f);

        XRBaseInteractable interactable;
        MaterialPropertyBlock propertyBlock;

        public MuseumExhibitData Data => data;
        public string ZoneId => zoneId;
        public MuseumDisplayCaseCover ProtectiveCover => protectiveCover;
        public bool IsProtectedByCover => protectiveCover != null && !protectiveCover.IsRemoved;
        public bool CanBePickedUp => !IsProtectedByCover;

        void Awake()
        {
            interactable = GetComponent<XRBaseInteractable>();
            propertyBlock = new MaterialPropertyBlock();
            if (interactable != null)
            {
                interactable.hoverEntered.AddListener(HandleHoverEntered);
                interactable.hoverExited.AddListener(HandleHoverExited);
                interactable.selectEntered.AddListener(HandleSelectEntered);
            }
            SetHighlight(false);
        }

        void OnDestroy()
        {
            if (interactable == null)
                return;
            interactable.hoverEntered.RemoveListener(HandleHoverEntered);
            interactable.hoverExited.RemoveListener(HandleHoverExited);
            interactable.selectEntered.RemoveListener(HandleSelectEntered);
        }

        void HandleHoverEntered(HoverEnterEventArgs _)
        {
            SetHighlight(true);
        }

        void HandleHoverExited(HoverExitEventArgs _)
        {
            SetHighlight(false);
        }

        void HandleSelectEntered(SelectEnterEventArgs _)
        {
            HandleSelected();
        }

        void HandleSelected()
        {
            if (MuseumSystem.Instance != null)
                MuseumSystem.Instance.PlayNarration(this);
        }

        void SetHighlight(bool highlighted)
        {
            if (highlightRenderer == null)
                return;

            if (!highlighted)
            {
                highlightRenderer.SetPropertyBlock(null);
                return;
            }

            highlightRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_BaseColor", hoverColor);
            propertyBlock.SetColor("_Color", hoverColor);
            highlightRenderer.SetPropertyBlock(propertyBlock);
        }

        public void Configure(MuseumExhibitData exhibitData, string exhibitZoneId)
        {
            data = exhibitData;
            zoneId = exhibitZoneId;
        }

        public void ConfigureColors(Color baseColor, Color selectedColor)
        {
            idleColor = baseColor;
            hoverColor = selectedColor;
        }

        public void SetHighlightRendererForBuilder(Renderer renderer)
        {
            highlightRenderer = renderer;
        }

        public void SetProtectiveCover(MuseumDisplayCaseCover cover)
        {
            protectiveCover = cover;
        }
    }
}
