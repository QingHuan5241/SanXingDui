using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ArchaeologyMuseum
{
    public sealed class MuseumInfoPanel : MonoBehaviour
    {
        const float PanelBaseSideMargin = 0.72f;
        const float PanelForwardOffset = 0.12f;
        const float PanelMinEyeHeight = 1.45f;
        const float PanelMaxEyeHeight = 1.75f;
        const float DefaultPanelScale = 0.00096f;

        [SerializeField] float panelScale = DefaultPanelScale;
        [SerializeField] bool repositionOnExhibitChanged = true;

        GameObject canvasObject;
        Canvas canvas;
        RectTransform panelRect;
        Text titleText;
        Text metadataText;
        Text craftText;
        Text descriptionText;
        Button closeButton;
        Camera viewerCamera;
        MuseumExhibit currentExhibit;
        static Font uiFont;
        bool isVisible;
        bool hasPlacedPanel;

        public bool IsVisible => isVisible;

        public void Show(MuseumExhibit exhibit)
        {
            if (exhibit == null || exhibit.Data == null)
                return;

            var data = exhibit.Data;
            var isDifferentExhibit = currentExhibit != exhibit;

            EnsureEventSystem();
            EnsureBuilt();
            EnsureViewerCamera();

            titleText.text = string.IsNullOrWhiteSpace(data.DisplayName) ? data.ExhibitId : data.DisplayName;
            metadataText.text = string.IsNullOrWhiteSpace(data.Period) ? string.Empty : data.Period;
            metadataText.gameObject.SetActive(!string.IsNullOrWhiteSpace(data.Period));
            craftText.text = string.IsNullOrWhiteSpace(data.Craft)
                ? string.Empty
                : $"工艺：{data.Craft}";
            craftText.gameObject.SetActive(!string.IsNullOrWhiteSpace(data.Craft));
            var desc = string.IsNullOrWhiteSpace(data.Description)
                ? "暂无展品介绍。"
                : data.Description;
            descriptionText.fontSize = desc.Length > 135 ? 32 : (desc.Length > 95 ? 35 : 38);
            descriptionText.text = desc;

            if (!hasPlacedPanel || (repositionOnExhibitChanged && isDifferentExhibit))
            {
                PositionBesideExhibit(exhibit.transform);
                hasPlacedPanel = true;
            }

            currentExhibit = exhibit;
            canvasObject.SetActive(true);
            isVisible = true;
        }

        public void Hide()
        {
            if (canvasObject != null)
                canvasObject.SetActive(false);
            isVisible = false;
        }

        void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindObjectOfType<EventSystem>() != null)
                return;

            var eventSystemObject = new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(XRUIInputModule));
            DontDestroyOnLoad(eventSystemObject);
        }

        void EnsureBuilt()
        {
            if (canvasObject != null)
                return;

            canvasObject = new GameObject(
                "Museum Info Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 2f;

            panelRect = canvasObject.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(960f, 740f);
            panelRect.localScale = Vector3.one * panelScale;

            var background = CreateUiObject<Image>("Panel Background", panelRect);
            var backgroundRect = background.rectTransform;
            Stretch(backgroundRect);
            background.color = new Color(0.035f, 0.055f, 0.08f, 0.96f);

            var accent = CreateUiObject<Image>("Panel Accent", panelRect);
            var accentRect = accent.rectTransform;
            SetRect(accentRect, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, -12f), new Vector2(0.5f, 1f));
            accent.color = new Color(0.9f, 0.62f, 0.18f, 1f);

            titleText = CreateText("Exhibit Title", panelRect, 54, Color.white, TextAnchor.MiddleCenter);
            SetRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -98f), new Vector2(-36f, -18f), new Vector2(0.5f, 0.5f));

            metadataText = CreateText("Exhibit Metadata", panelRect, 28, new Color(0.75f, 0.84f, 0.94f), TextAnchor.MiddleCenter);
            SetRect(metadataText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -138f), new Vector2(-36f, -98f), new Vector2(0.5f, 0.5f));

            craftText = CreateText("Exhibit Craft", panelRect, 28, new Color(0.96f, 0.78f, 0.42f), TextAnchor.MiddleCenter);
            craftText.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(craftText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -182f), new Vector2(-36f, -140f), new Vector2(0.5f, 0.5f));

            descriptionText = CreateText("Exhibit Description", panelRect, 34, new Color(0.92f, 0.95f, 0.98f), TextAnchor.UpperLeft);
            descriptionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descriptionText.verticalOverflow = VerticalWrapMode.Overflow;
            descriptionText.lineSpacing = 1.16f;
            SetRect(descriptionText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(38f, -622f), new Vector2(-38f, -190f), new Vector2(0.5f, 0.5f));

            var closeObject = CreateUiObject<Image>("Close Button", panelRect);
            var closeRect = closeObject.rectTransform;
            SetRect(closeRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-120f, 28f), new Vector2(120f, 94f), new Vector2(0.5f, 0.5f));
            closeObject.color = new Color(0.78f, 0.23f, 0.18f, 1f);
            closeButton = closeObject.gameObject.AddComponent<Button>();
            closeButton.targetGraphic = closeObject;
            closeButton.transition = Selectable.Transition.ColorTint;
            closeButton.colors = new ColorBlock
            {
                normalColor = new Color(0.78f, 0.23f, 0.18f, 1f),
                highlightedColor = new Color(1f, 0.68f, 0.18f, 1f),
                pressedColor = new Color(0.58f, 0.12f, 0.08f, 1f),
                selectedColor = new Color(1f, 0.68f, 0.18f, 1f),
                disabledColor = new Color(0.25f, 0.25f, 0.25f, 0.55f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            closeButton.onClick.AddListener(Hide);

            var closeText = CreateText("Close Label", closeRect, 28, Color.white, TextAnchor.MiddleCenter);
            Stretch(closeText.rectTransform);
            closeText.text = "关闭";

            Hide();
        }

        void EnsureViewerCamera()
        {
            if (viewerCamera != null)
                return;

            viewerCamera = Camera.main;
            if (viewerCamera == null)
                viewerCamera = FindObjectOfType<Camera>();

            if (canvas != null)
                canvas.worldCamera = viewerCamera;

            if (viewerCamera == null)
                Debug.LogWarning("[Museum] Info panel could not find a viewer camera.");
        }

        void PositionBesideExhibit(Transform exhibitTransform)
        {
            if (viewerCamera == null || exhibitTransform == null)
                return;

            var cameraTransform = viewerCamera.transform;
            var exhibitPosition = exhibitTransform.position;
            var cameraRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            if (cameraRight.sqrMagnitude < 0.001f)
                cameraRight = Vector3.right;

            var exhibitFromCamera = exhibitPosition - cameraTransform.position;
            var sideSign = Vector3.Dot(exhibitFromCamera, cameraRight) >= 0f ? 1f : -1f;
            var towardViewer = Vector3.ProjectOnPlane(cameraTransform.position - exhibitPosition, Vector3.up).normalized;

            // Scale side offset dynamically using the exhibit's actual collider bounds so huge statues/trees never overlap the panel
            var halfWidth = 0.35f;
            var exhibitCollider = exhibitTransform.GetComponent<Collider>();
            if (exhibitCollider != null)
                halfWidth = Mathf.Max(exhibitCollider.bounds.extents.x, exhibitCollider.bounds.extents.z);

            var sideOffset = halfWidth + PanelBaseSideMargin;
            var targetY = Mathf.Clamp(exhibitPosition.y + 0.18f, PanelMinEyeHeight, PanelMaxEyeHeight);

            var rawPos = exhibitPosition
                + cameraRight * (sideSign * sideOffset)
                + towardViewer * PanelForwardOffset;
            rawPos.y = targetY;

            panelRect.position = rawPos;
            FaceViewerOnce();
        }

        void FaceViewerOnce()
        {
            if (viewerCamera == null || panelRect == null)
                return;

            var direction = Vector3.ProjectOnPlane(viewerCamera.transform.position - panelRect.position, Vector3.up);
            if (direction.sqrMagnitude > 0.001f)
                panelRect.rotation = Quaternion.LookRotation(-direction.normalized, Vector3.up);
        }

        static T CreateUiObject<T>(string objectName, Transform parent) where T : Component
        {
            var objectInstance = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            objectInstance.transform.SetParent(parent, false);
            return objectInstance.GetComponent<T>();
        }

        static Text CreateText(string objectName, Transform parent, int fontSize, Color color, TextAnchor alignment)
        {
            var text = CreateUiObject<Text>(objectName, parent);
            text.font = GetUiFont();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        static Font GetUiFont()
        {
            if (uiFont != null)
                return uiFont;

            uiFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "Arial" },
                32);
            if (uiFont == null)
                uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return uiFont;
        }

        static void Stretch(RectTransform rect)
        {
            SetRect(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        }

        static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Vector2 pivot)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            rect.pivot = pivot;
        }
    }
}
