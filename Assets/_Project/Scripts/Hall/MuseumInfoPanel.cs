using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ArchaeologyMuseum
{
    public sealed class MuseumInfoPanel : MonoBehaviour
    {
        const float PanelSideOffset = 1.05f;
        const float PanelVerticalOffset = 0.28f;
        const float PanelForwardOffset = 0.08f;
        const float DefaultPanelScale = 0.0016f * 0.8f * 0.8f;

        [SerializeField] float panelScale = DefaultPanelScale;
        [SerializeField] bool repositionOnExhibitChanged = true;

        GameObject canvasObject;
        Canvas canvas;
        RectTransform panelRect;
        Text titleText;
        Text metadataText;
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
            metadataText.text = string.IsNullOrWhiteSpace(data.Period)
                ? data.ExhibitId
                : $"{data.Period}  ·  {data.ExhibitId}";
            descriptionText.text = string.IsNullOrWhiteSpace(data.Description)
                ? "暂无展品介绍。"
                : data.Description;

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
            scaler.dynamicPixelsPerUnit = 10f;

            panelRect = canvasObject.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(900f, 600f);
            panelRect.localScale = Vector3.one * panelScale;

            var background = CreateUiObject<Image>("Panel Background", panelRect);
            var backgroundRect = background.rectTransform;
            Stretch(backgroundRect);
            background.color = new Color(0.035f, 0.055f, 0.08f, 0.96f);

            var accent = CreateUiObject<Image>("Panel Accent", panelRect);
            var accentRect = accent.rectTransform;
            SetRect(accentRect, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, -12f), new Vector2(0.5f, 1f));
            accent.color = new Color(0.9f, 0.62f, 0.18f, 1f);

            titleText = CreateText("Exhibit Title", panelRect, 52, Color.white, TextAnchor.MiddleCenter);
            SetRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(55f, -118f), new Vector2(-55f, -25f), new Vector2(0.5f, 0.5f));

            metadataText = CreateText("Exhibit Metadata", panelRect, 28, new Color(0.78f, 0.86f, 0.95f), TextAnchor.MiddleCenter);
            SetRect(metadataText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(55f, -170f), new Vector2(-55f, -120f), new Vector2(0.5f, 0.5f));

            descriptionText = CreateText("Exhibit Description", panelRect, 34, new Color(0.92f, 0.95f, 0.98f), TextAnchor.UpperLeft);
            descriptionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descriptionText.verticalOverflow = VerticalWrapMode.Overflow;
            SetRect(descriptionText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(65f, -445f), new Vector2(-65f, -205f), new Vector2(0.5f, 0.5f));

            var closeObject = CreateUiObject<Image>("Close Button", panelRect);
            var closeRect = closeObject.rectTransform;
            SetRect(closeRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-120f, 42f), new Vector2(120f, 112f), new Vector2(0.5f, 0.5f));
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

            panelRect.position = exhibitPosition
                + cameraRight * (sideSign * PanelSideOffset)
                + Vector3.up * PanelVerticalOffset
                + towardViewer * PanelForwardOffset;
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
                64);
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
