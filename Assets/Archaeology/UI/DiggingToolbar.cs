using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Archaeology.UI
{
    public sealed class DiggingToolbar : MonoBehaviour
    {
        public List<DiggingToolSlot> toolSlots = new List<DiggingToolSlot>();
        public DiggingToolId initialTool = DiggingToolId.Shovel;
        public Button backpackButton;
        public GameObject backpackPanel;
        public Text currentToolLabel;
        public Text feedbackLabel;
        public Text backpackSummaryLabel;
        public Text backpackContentsLabel;

        [Header("Player View")]
        [Tooltip("Leave empty to follow the camera tagged MainCamera.")]
        [SerializeField] Camera playerCamera;
        [SerializeField, Min(0.5f)] float distanceFromEyes = 1.2f;
        [SerializeField, Min(0.1f)] float toolbarWidth = 0.6f;
        [SerializeField, Range(0.05f, 0.35f)] float bottomMargin = 0.1f;

        [Header("Controller Buttons")]
        [SerializeField] string previousToolBinding = "<XRController>{LeftHand}/{PrimaryButton}";
        [SerializeField] string nextToolBinding = "<XRController>{LeftHand}/{SecondaryButton}";

        public event Action<DiggingToolId> ToolSelected;

        public DiggingToolId CurrentTool { get; private set; }
        public bool HasSelectedTool { get; private set; }

        Canvas toolbarCanvas;
        RectTransform toolbarRect;
        Camera attachedCamera;
        InputAction previousToolAction;
        InputAction nextToolAction;

        void Awake()
        {
            toolbarCanvas = GetComponent<Canvas>();
            toolbarRect = GetComponent<RectTransform>();
            ApplyOverlayMaterial();
            ConfigureLayout();

            if (toolSlots == null || toolSlots.Count == 0)
                toolSlots = GetComponentsInChildren<DiggingToolSlot>(true).ToList();

            foreach (var slot in toolSlots)
                slot.Bind(toolId => SelectTool(toolId));

            if (backpackButton != null)
                backpackButton.onClick.AddListener(ToggleBackpack);
            if (backpackPanel != null)
                backpackPanel.SetActive(false);

            if (!SelectTool(initialTool, false))
            {
                var firstAvailable = toolSlots.FirstOrDefault(slot => slot.unlocked);
                if (firstAvailable != null)
                    SelectTool(firstAvailable.toolId, false);
                else
                    RefreshVisuals();
            }
        }

        void OnEnable()
        {
            previousToolAction = new InputAction("Previous digging tool", InputActionType.Button, previousToolBinding);
            nextToolAction = new InputAction("Next digging tool", InputActionType.Button, nextToolBinding);
            previousToolAction.performed += OnPreviousTool;
            nextToolAction.performed += OnNextTool;
            previousToolAction.Enable();
            nextToolAction.Enable();
        }

        void LateUpdate()
        {
            var cameraToUse = playerCamera != null && playerCamera.isActiveAndEnabled ? playerCamera : Camera.main;
            if (cameraToUse == null || toolbarCanvas == null || toolbarRect == null)
                return;

            if (attachedCamera != cameraToUse || transform.parent != cameraToUse.transform)
            {
                attachedCamera = cameraToUse;
                transform.SetParent(cameraToUse.transform, false);
                toolbarCanvas.worldCamera = cameraToUse;
            }

            PositionInView(cameraToUse);
        }

        void ApplyOverlayMaterial()
        {
            var overlayMaterial = Resources.Load<Material>("DiggingToolbarOverlay");
            if (overlayMaterial == null)
                return;

            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
                graphic.material = overlayMaterial;
        }

        void ConfigureLayout()
        {
            if (feedbackLabel != null)
            {
                var feedbackRect = feedbackLabel.rectTransform;
                feedbackRect.anchoredPosition = new Vector2(0f, -120f);
                feedbackRect.sizeDelta = new Vector2(520f, 26f);
                feedbackLabel.alignment = TextAnchor.MiddleCenter;
            }

            if (backpackPanel != null && toolbarRect != null && backpackPanel.transform is RectTransform backpackRect)
            {
                backpackRect.anchoredPosition = new Vector2(260f, (toolbarRect.rect.height + backpackRect.rect.height) * 0.5f + 12f);
            }
        }

        void PositionInView(Camera viewCamera)
        {
            float left, right, bottom, top;
            if (viewCamera.stereoEnabled)
            {
                var leftEye = viewCamera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left);
                var rightEye = viewCamera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right);
                if (TryGetProjectionBounds(leftEye, out var leftL, out var leftR, out var leftB, out var leftT) &&
                    TryGetProjectionBounds(rightEye, out var rightL, out var rightR, out var rightB, out var rightT))
                {
                    left = Mathf.Max(leftL, rightL);
                    right = Mathf.Min(leftR, rightR);
                    bottom = Mathf.Max(leftB, rightB);
                    top = Mathf.Min(leftT, rightT);
                }
                else
                {
                    GetCameraBounds(viewCamera, out left, out right, out bottom, out top);
                }
            }
            else
            {
                GetCameraBounds(viewCamera, out left, out right, out bottom, out top);
            }

            var distance = Mathf.Max(0.5f, distanceFromEyes);
            var safeWidth = Mathf.Max(0.1f, (right - left) * distance * 0.72f);
            var width = Mathf.Min(Mathf.Max(0.1f, toolbarWidth), safeWidth);
            var scale = width / Mathf.Max(1f, toolbarRect.rect.width);
            var height = toolbarRect.rect.height * scale;
            var bottomInView = Mathf.Lerp(bottom, top, Mathf.Clamp(bottomMargin, 0.05f, 0.35f)) * distance;

            toolbarRect.localScale = Vector3.one * scale;
            toolbarRect.localPosition = new Vector3(0f, bottomInView + height * 0.5f, distance);
            toolbarRect.localRotation = Quaternion.identity;
        }

        static bool TryGetProjectionBounds(Matrix4x4 projection, out float left, out float right, out float bottom, out float top)
        {
            left = right = bottom = top = 0f;
            if (Mathf.Abs(projection.m00) < 0.0001f || Mathf.Abs(projection.m11) < 0.0001f)
                return false;

            left = (projection.m02 - 1f) / projection.m00;
            right = (projection.m02 + 1f) / projection.m00;
            bottom = (projection.m12 - 1f) / projection.m11;
            top = (projection.m12 + 1f) / projection.m11;
            return left < right && bottom < top;
        }

        static void GetCameraBounds(Camera viewCamera, out float left, out float right, out float bottom, out float top)
        {
            top = Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            bottom = -top;
            right = top * viewCamera.aspect;
            left = -right;
        }

        public bool SelectTool(DiggingToolId toolId)
        {
            return SelectTool(toolId, true);
        }

        public void SelectPreviousTool() => SelectRelativeTool(-1);

        public void SelectNextTool() => SelectRelativeTool(1);

        void OnPreviousTool(InputAction.CallbackContext context) => SelectPreviousTool();

        void OnNextTool(InputAction.CallbackContext context) => SelectNextTool();

        void SelectRelativeTool(int direction)
        {
            if (toolSlots == null || toolSlots.Count == 0)
                return;

            var currentIndex = HasSelectedTool ? toolSlots.FindIndex(slot => slot.toolId == CurrentTool) : -1;
            if (currentIndex < 0)
                currentIndex = direction > 0 ? -1 : 0;

            for (var step = 1; step <= toolSlots.Count; step++)
            {
                var index = (currentIndex + direction * step + toolSlots.Count) % toolSlots.Count;
                var candidate = toolSlots[index];
                if (!candidate.unlocked)
                    continue;

                if (!HasSelectedTool || candidate.toolId != CurrentTool)
                    SelectTool(candidate.toolId, true);
                return;
            }
        }

        public void SetToolUnlocked(DiggingToolId toolId, bool isUnlocked)
        {
            var slot = toolSlots.FirstOrDefault(item => item.toolId == toolId);
            if (slot == null)
                return;

            slot.unlocked = isUnlocked;
            if (isUnlocked && !HasSelectedTool)
            {
                SelectTool(toolId, true);
                return;
            }

            if (!isUnlocked && HasSelectedTool && CurrentTool == toolId)
            {
                HasSelectedTool = false;
                var next = toolSlots.FirstOrDefault(item => item.unlocked);
                if (next != null)
                    SelectTool(next.toolId, true);
            }

            RefreshVisuals();
        }

        public bool IsToolUnlocked(DiggingToolId toolId)
        {
            var slot = toolSlots.FirstOrDefault(item => item.toolId == toolId);
            return slot != null && slot.unlocked;
        }

        bool SelectTool(DiggingToolId toolId, bool notify)
        {
            var slot = toolSlots.FirstOrDefault(item => item.toolId == toolId);
            if (slot == null || !slot.unlocked)
                return false;

            CurrentTool = toolId;
            HasSelectedTool = true;
            RefreshVisuals();
            if (notify)
                ToolSelected?.Invoke(toolId);
            return true;
        }

        void ToggleBackpack()
        {
            if (backpackPanel == null)
                return;

            backpackPanel.SetActive(!backpackPanel.activeSelf);
            RefreshInventoryText();
        }

        void RefreshVisuals()
        {
            foreach (var slot in toolSlots)
                slot.ApplyVisualState(HasSelectedTool && slot.toolId == CurrentTool);

            var selected = toolSlots.FirstOrDefault(slot => HasSelectedTool && slot.toolId == CurrentTool);
            if (currentToolLabel != null)
                currentToolLabel.text = selected != null ? $"当前使用  {selected.displayName}" : "暂无可用工具";
            if (feedbackLabel != null)
                feedbackLabel.text = HasSelectedTool ? "左手 X 上一工具   Y 下一工具" : "暂无可用工具";
            RefreshInventoryText();
        }

        void RefreshInventoryText()
        {
            var availableCount = toolSlots.Count(slot => slot.unlocked);
            if (backpackSummaryLabel != null)
                backpackSummaryLabel.text = $"{availableCount} 件可用";

            if (backpackContentsLabel != null)
            {
                backpackContentsLabel.text = string.Join("\n", toolSlots.Select(slot =>
                    $"{slot.displayName}    {(slot.unlocked ? "可用" : "未解锁")}"));
            }
        }

        void OnDisable()
        {
            if (previousToolAction != null)
            {
                previousToolAction.performed -= OnPreviousTool;
                previousToolAction.Dispose();
                previousToolAction = null;
            }
            if (nextToolAction != null)
            {
                nextToolAction.performed -= OnNextTool;
                nextToolAction.Dispose();
                nextToolAction = null;
            }
        }

        void OnDestroy()
        {
            if (backpackButton != null)
                backpackButton.onClick.RemoveListener(ToggleBackpack);
        }
    }
}
