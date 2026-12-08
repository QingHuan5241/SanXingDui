using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ArchaeologyMuseum
{
    [RequireComponent(typeof(Collider))]
    public sealed class MuseumExhibit : MonoBehaviour
    {
        static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        static readonly int EmissionColorPropertyId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] MuseumExhibitData data;
        [SerializeField] string zoneId = "MainGallery";
        [SerializeField] Renderer highlightRenderer;
        [SerializeField] Renderer[] highlightRenderers;
        [SerializeField] MuseumDisplayCaseCover protectiveCover;
        [SerializeField] bool useEmissionOnlyHighlight;
        [SerializeField] Color idleColor = new Color(0.22f, 0.5f, 0.72f);
        [SerializeField] Color hoverColor = new Color(0.95f, 0.72f, 0.25f);
        [SerializeField] Color hoverEmissionColor = new Color(0.22f, 0.16f, 0.04f, 1f);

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
            if (highlightRenderers != null && highlightRenderers.Length > 0)
            {
                for (var i = 0; i < highlightRenderers.Length; i++)
                    ApplyHighlightToRenderer(highlightRenderers[i], highlighted);
                return;
            }

            if (highlightRenderer != null)
                ApplyHighlightToRenderer(highlightRenderer, highlighted);
        }

        void ApplyHighlightToRenderer(Renderer targetRenderer, bool highlighted)
        {
            if (targetRenderer == null)
                return;

            if (!highlighted)
            {
                targetRenderer.SetPropertyBlock(null);
                return;
            }

            targetRenderer.GetPropertyBlock(propertyBlock);
            if (useEmissionOnlyHighlight)
            {
                propertyBlock.SetColor(EmissionColorPropertyId, hoverEmissionColor);
            }
            else
            {
                propertyBlock.SetColor(BaseColorPropertyId, hoverColor);
                propertyBlock.SetColor(ColorPropertyId, hoverColor);
            }
            targetRenderer.SetPropertyBlock(propertyBlock);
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
            highlightRenderers = renderer != null ? new[] { renderer } : null;
            useEmissionOnlyHighlight = false;
        }

        public void SetHighlightRenderersForBuilder(Renderer[] renderers, bool emissionOnly = true)
        {
            highlightRenderers = renderers;
            highlightRenderer = renderers != null && renderers.Length > 0 ? renderers[0] : null;
            useEmissionOnlyHighlight = emissionOnly;
        }

        public void SetProtectiveCover(MuseumDisplayCaseCover cover)
        {
            protectiveCover = cover;
        }
    }
}
