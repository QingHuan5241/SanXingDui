using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace Archaeology.Toolbelt
{
    /// <summary>
    /// VR 径向轮盘工具栏主控（绝区零转盘风格）：
    /// - 长按左手柄 X 键唤出转盘
    /// - 按住 X 期间，左手柄向对应方向移动（或推动左手摇杆）即可高亮选中对应扇区工具
    /// - 手柄停留在中心圆区域松开 X 则取消切换并关闭转盘；停留在工具扇区松开 X 则切换为该工具
    /// </summary>
    public sealed class ArchaeologyRadialMenu : MonoBehaviour
    {
        [Header("Radial Slots")]
        [SerializeField] List<RadialToolSlot> slots = new List<RadialToolSlot>();
        [SerializeField] ArchaeologyToolType initialTool = ArchaeologyToolType.Compass;

        [Header("UI References")]
        [SerializeField] RectTransform wheelRoot;
        [SerializeField] CanvasGroup wheelCanvasGroup;
        [SerializeField] RadialHubGraphic hubGraphic;
        [SerializeField] RectTransform cursorIndicator;
        [SerializeField] TMP_Text centerTitleLabel;
        [SerializeField] TMP_Text centerSubLabel;
        [SerializeField] CanvasGroup toastCanvasGroup;
        [SerializeField] TMP_Text toastLabel;
        [SerializeField] Material overlayMaterial;

        [Header("VR Input (Hold Left X + Left Controller Direction)")]
        [Tooltip("长按唤出转盘的按键，默认左手柄 X 键（PrimaryButton）。")]
        [SerializeField] InputActionProperty holdOpenAction = new InputActionProperty(
            new InputAction("HoldOpenRadial", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}"));

        [Tooltip("可选辅助：同时支持左手摇杆方向选择（在 XR Simulator 或摇杆模式下非常顺手）。")]
        [SerializeField] InputActionProperty thumbstickDirectionAction = new InputActionProperty(
            new InputAction("LeftThumbstick", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}"));

        [Tooltip("长按多少秒后唤出转盘（默认 0.18 秒，避免误触同时响应迅速）。")]
        [SerializeField, Range(0.05f, 0.8f)] float holdDurationToOpen = 0.18f;

        [Tooltip("测试用：勾选后长按电脑键盘 X 键即可与 VR 左手柄 X 键一样唤出转盘（支持鼠标拖动或方向键/A/D选方向，放中间松开取消）。")]
        [SerializeField] bool enableKeyboardXTest = true;

        [Tooltip("电脑键盘 X 测试模式下，鼠标离中心点的取消死区（像素）。")]
        [SerializeField, Range(10f, 80f)] float mouseCancelRadiusPx = 28f;

        [Tooltip("电脑键盘 X 测试模式下，鼠标满偏转距离（像素）。")]
        [SerializeField, Range(50f, 240f)] float mouseMaxDeflectPx = 110f;

        [Header("Left Hand Spatial Selection")]
        [SerializeField] Camera playerCamera;
        [SerializeField] Transform leftControllerTransform;
        [SerializeField] HapticImpulsePlayer leftHaptics;

        [Tooltip("左手柄离开初始中心点小于该距离（米）视为在中间取消区域。")]
        [SerializeField, Range(0.015f, 0.12f)] float handCancelRadiusMeters = 0.04f;

        [Tooltip("左手柄偏移达到该距离（米）时，中心游标到达最大半径。")]
        [SerializeField, Range(0.05f, 0.25f)] float handMaxDeflectMeters = 0.11f;

        [Tooltip("左手摇杆死区（大于该值时优先采用摇杆方向）。")]
        [SerializeField, Range(0.15f, 0.7f)] float thumbstickDeadzone = 0.35f;

        [Tooltip("当前槽位有工具但周围空槽多时：若开启，指向空槽自动吸附到最近的工具槽；关闭则严格按 8 扇区命中。")]
        [SerializeField] bool snapToNearestPopulatedSlot = false;

        [Header("VR Placement & Animation")]
        [SerializeField, Min(0.35f)] float distanceFromEyes = 0.85f;
        [SerializeField, Range(-0.3f, 0.15f)] float verticalOffset = -0.04f;
        [SerializeField, Min(0.2f)] float wheelDiameterMeters = 0.62f;
        [SerializeField, Range(6f, 30f)] float openAnimSpeed = 18f;
        [SerializeField, Range(0.5f, 4f)] float toastDuration = 1.8f;

        [Header("空槽位")]
        [Tooltip("选中空槽位时，把它当作「空手」（收起当前工具）并发出 OnEmptySlotSelected。\n" +
                 "关闭时保持原行为：点空槽什么都不发生。")]
        [SerializeField] bool allowEmptySlotAsNone = true;

        public event Action<ArchaeologyToolType> OnToolChanged;

        /// <summary>选中了空槽位（hasTool = false 的扇区）。</summary>
        public event Action OnEmptySlotSelected;

        public ArchaeologyToolType CurrentTool { get; private set; }
        public bool IsWheelOpen { get; private set; }
        public int HoveredSlotIndex { get; private set; } = -1;

        Canvas rootCanvas;
        RectTransform rootRect;
        Camera cachedCamera;
        InputAction ownedHoldAction;
        InputAction ownedStickAction;

        bool wasHoldPressed;
        float holdTimer;
        Vector3 handAnchorWorldPos;
        bool hasHandAnchor;
        Vector2 mouseAnchorScreenPos;
        bool hasMouseAnchor;
        float wheelOpenAnim;
        float toastTimer;

        const float CursorMaxUiRadius = 46f;

        public void ConfigureReferences(
            List<RadialToolSlot> radialSlots,
            RectTransform wheel,
            CanvasGroup wheelGroup,
            RadialHubGraphic hub,
            RectTransform cursor,
            TMP_Text centerTitle,
            TMP_Text centerSub,
            CanvasGroup toastGroup,
            TMP_Text toastText,
            Material uiOverlayMat)
        {
            slots = radialSlots ?? new List<RadialToolSlot>();
            wheelRoot = wheel;
            wheelCanvasGroup = wheelGroup;
            hubGraphic = hub;
            cursorIndicator = cursor;
            centerTitleLabel = centerTitle;
            centerSubLabel = centerSub;
            toastCanvasGroup = toastGroup;
            toastLabel = toastText;
            overlayMaterial = uiOverlayMat;
        }

        void Awake()
        {
            rootCanvas = GetComponent<Canvas>();
            rootRect = GetComponent<RectTransform>();

            ApplyOverlayMaterial();
            ResolveXRReferences();

            if (slots == null || slots.Count == 0)
            {
                slots = new List<RadialToolSlot>();
                GetComponentsInChildren(true, slots);
            }

            CurrentTool = initialTool;
            HoveredSlotIndex = -1;
            IsWheelOpen = false;
            wheelOpenAnim = 0f;

            // 运行时默认隐藏转盘，等待长按 X 唤出
            SetWheelVisibleImmediate(false);
            if (toastCanvasGroup != null)
                toastCanvasGroup.alpha = 0f;

            RefreshAllSlotsVisuals();
        }

        void OnEnable()
        {
            BindInputActions();
        }

        void OnDisable()
        {
            UnbindInputActions();
            if (IsWheelOpen)
                CloseWheel(false);
        }

        void Update()
        {
            var isPressed = IsHoldTriggerPressed();

            if (isPressed)
            {
                if (!wasHoldPressed)
                    holdTimer = 0f;

                holdTimer += Time.unscaledDeltaTime;

                if (!IsWheelOpen && holdTimer >= holdDurationToOpen)
                    OpenWheel();
            }
            else if (wasHoldPressed)
            {
                if (IsWheelOpen)
                    CloseWheel(true);

                holdTimer = 0f;
            }

            wasHoldPressed = isPressed;

            if (IsWheelOpen)
                UpdateSelectionFromLeftController();

            UpdateAnimations();
        }

        void OpenWheel()
        {
            ResolveXRReferences();
            var cam = ResolveCamera();

            IsWheelOpen = true;
            HoveredSlotIndex = -1;
            hasHandAnchor = false;
            hasMouseAnchor = false;

            if (cam != null)
            {
                if (rootCanvas != null)
                    rootCanvas.worldCamera = cam;

                ApplyWorldScale();

                // 转盘在视野前方舒适距离展开并朝向玩家双眼
                var forward = cam.transform.forward;
                if (forward.sqrMagnitude < 0.0001f)
                    forward = Vector3.forward;
                else
                    forward.Normalize();

                var spawnPos = cam.transform.position + forward * distanceFromEyes + cam.transform.up * verticalOffset;
                transform.position = spawnPos;
                transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }

            if (leftControllerTransform != null)
            {
                handAnchorWorldPos = leftControllerTransform.position;
                hasHandAnchor = true;
            }

            if (Mouse.current != null)
            {
                mouseAnchorScreenPos = Mouse.current.position.ReadValue();
                hasMouseAnchor = true;
            }

            if (wheelRoot != null)
                wheelRoot.gameObject.SetActive(true);

            RefreshAllSlotsVisuals();
            UpdateCenterDisplay();
            SendHaptic(0.18f, 0.03f);
        }

        void CloseWheel(bool confirmSelection)
        {
            var selectedIndex = HoveredSlotIndex;
            IsWheelOpen = false;
            HoveredSlotIndex = -1;
            hasHandAnchor = false;
            hasMouseAnchor = false;

            if (confirmSelection && selectedIndex >= 0 && selectedIndex < slots.Count)
            {
                var targetSlot = slots[selectedIndex];
                if (targetSlot != null && targetSlot.HasTool)
                {
                    var changed = CurrentTool != targetSlot.ToolType;
                    CurrentTool = targetSlot.ToolType;
                    ShowToast($"已切换：{targetSlot.DisplayName}");
                    SendHaptic(0.35f, 0.05f);
                    if (changed)
                        OnToolChanged?.Invoke(CurrentTool);
                }
                else if (targetSlot != null && !targetSlot.HasTool && allowEmptySlotAsNone)
                {
                    // 空槽位 = 空手。
                    // 原逻辑会直接忽略空槽，这里补一条事件通知，
                    // 让外部能把手里的工具收起来。
                    ShowToast("已收起工具");
                    SendHaptic(0.35f, 0.05f);
                    OnEmptySlotSelected?.Invoke();
                }
            }

            RefreshAllSlotsVisuals();
        }

        void UpdateSelectionFromLeftController()
        {
            var input2D = Vector2.zero;
            var hasDirection = false;

            // 1. 优先读取左手柄摇杆（若推离死区）
            var stickAction = thumbstickDirectionAction.action ?? ownedStickAction;
            if (stickAction != null)
            {
                var stick = stickAction.ReadValue<Vector2>();
                if (stick.magnitude >= thumbstickDeadzone)
                {
                    input2D = Vector2.ClampMagnitude(stick, 1f);
                    hasDirection = true;
                }
            }

            // 2. 主交互：读取左手柄空间位移（相对于唤出转盘时的初始中心点，投影到转盘平面）
            if (!hasDirection && leftControllerTransform != null)
            {
                if (!hasHandAnchor)
                {
                    handAnchorWorldPos = leftControllerTransform.position;
                    hasHandAnchor = true;
                }

                var deltaWorld = leftControllerTransform.position - handAnchorWorldPos;
                var localX = Vector3.Dot(deltaWorld, transform.right);
                var localY = Vector3.Dot(deltaWorld, transform.up);
                var planar = new Vector2(localX, localY);
                var dist = planar.magnitude;

                if (dist >= handCancelRadiusMeters)
                {
                    var norm = Mathf.Clamp01(dist / Mathf.Max(handCancelRadiusMeters + 0.01f, handMaxDeflectMeters));
                    input2D = planar.normalized * norm;
                    hasDirection = true;
                }
                else
                {
                    // 在中心取消区也平滑显示微弱游标位移，给玩家直观反馈
                    var norm = dist / Mathf.Max(0.01f, handMaxDeflectMeters);
                    input2D = planar.sqrMagnitude > 0.000001f ? planar.normalized * norm : Vector2.zero;
                }
            }

            // 3. 电脑键盘 X 测试模式：支持鼠标往对应方向拖动，或按方向键 / A / D 选方向，放中间松开取消
            if (!hasDirection && enableKeyboardXTest && Keyboard.current != null && Keyboard.current.xKey.isPressed)
            {
                var kx = 0f;
                var ky = 0f;
                if (Keyboard.current.leftArrowKey.isPressed || Keyboard.current.aKey.isPressed) kx -= 1f;
                if (Keyboard.current.rightArrowKey.isPressed || Keyboard.current.dKey.isPressed) kx += 1f;
                if (Keyboard.current.upArrowKey.isPressed || Keyboard.current.wKey.isPressed) ky += 1f;
                if (Keyboard.current.downArrowKey.isPressed || Keyboard.current.sKey.isPressed) ky -= 1f;

                if (kx != 0f || ky != 0f)
                {
                    input2D = new Vector2(kx, ky).normalized;
                    hasDirection = true;
                }
                else if (Mouse.current != null)
                {
                    if (!hasMouseAnchor)
                    {
                        mouseAnchorScreenPos = Mouse.current.position.ReadValue();
                        hasMouseAnchor = true;
                    }

                    var deltaPx = Mouse.current.position.ReadValue() - mouseAnchorScreenPos;
                    var distPx = deltaPx.magnitude;
                    if (distPx >= mouseCancelRadiusPx)
                    {
                        var norm = Mathf.Clamp01(distPx / Mathf.Max(mouseCancelRadiusPx + 1f, mouseMaxDeflectPx));
                        input2D = deltaPx.normalized * norm;
                        hasDirection = true;
                    }
                    else if (distPx > 0.5f)
                    {
                        input2D = deltaPx.normalized * (distPx / Mathf.Max(1f, mouseMaxDeflectPx));
                    }
                }
            }

            // 更新中心实时游标点位置（仅在移出死区边缘时沿外环显示，不遮挡中央文字）
            if (cursorIndicator != null)
            {
                var showCursor = input2D.magnitude > 0.25f;
                if (cursorIndicator.gameObject.activeSelf != showCursor)
                    cursorIndicator.gameObject.SetActive(showCursor);
                if (showCursor)
                    cursorIndicator.anchoredPosition = input2D.normalized * Mathf.Lerp(38f, 58f, input2D.magnitude);
            }

            var newHovered = hasDirection ? ResolveSlotIndexFromDirection(input2D) : -1;
            if (newHovered != HoveredSlotIndex)
            {
                HoveredSlotIndex = newHovered;
                RefreshAllSlotsVisuals();
                UpdateCenterDisplay();
                if (HoveredSlotIndex >= 0)
                    SendHaptic(0.14f, 0.02f);
            }
        }

        int ResolveSlotIndexFromDirection(Vector2 dir)
        {
            if (slots == null || slots.Count == 0 || dir.sqrMagnitude < 0.0001f)
                return -1;

            var angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            var bestIndex = -1;
            var bestDelta = float.MaxValue;

            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot == null)
                    continue;
                if (snapToNearestPopulatedSlot && !slot.HasTool)
                    continue;

                var delta = Mathf.Abs(Mathf.DeltaAngle(angleDeg, slot.CenterAngleDeg));
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        void RefreshAllSlotsVisuals()
        {
            if (slots == null)
                return;

            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot == null)
                    continue;

                var isHovered = i == HoveredSlotIndex;
                var isEquipped = slot.HasTool && slot.ToolType == CurrentTool;
                slot.ApplyState(isHovered, isEquipped);
            }

            if (hubGraphic != null)
                hubGraphic.HighlightCancelCore = IsWheelOpen && HoveredSlotIndex < 0;
        }

        void UpdateCenterDisplay()
        {
            if (centerTitleLabel == null && centerSubLabel == null)
                return;

            if (HoveredSlotIndex < 0 || HoveredSlotIndex >= slots.Count || slots[HoveredSlotIndex] == null)
            {
                if (centerTitleLabel != null)
                {
                    centerTitleLabel.text = "取消";
                    centerTitleLabel.color = new Color(0.86f, 0.89f, 0.92f, 1f);
                }
                if (centerSubLabel != null)
                {
                    centerSubLabel.text = "松开 X 取消";
                    centerSubLabel.color = new Color(0.62f, 0.66f, 0.72f, 1f);
                }
                return;
            }

            var hovered = slots[HoveredSlotIndex];
            if (hovered.HasTool)
            {
                if (centerTitleLabel != null)
                {
                    centerTitleLabel.text = hovered.DisplayName;
                    centerTitleLabel.color = new Color(0.98f, 0.87f, 0.06f, 1f);
                }
                if (centerSubLabel != null)
                {
                    centerSubLabel.text = "松开 X 切换";
                    centerSubLabel.color = new Color(0.96f, 0.94f, 0.82f, 1f);
                }
            }
            else
            {
                if (centerTitleLabel != null)
                {
                    centerTitleLabel.text = "空槽位";
                    centerTitleLabel.color = new Color(0.58f, 0.62f, 0.68f, 1f);
                }
                if (centerSubLabel != null)
                {
                    centerSubLabel.text = "松开 X 返回";
                    centerSubLabel.color = new Color(0.48f, 0.52f, 0.58f, 1f);
                }
            }
        }

        void UpdateAnimations()
        {
            var target = IsWheelOpen ? 1f : 0f;
            if (!Mathf.Approximately(wheelOpenAnim, target))
            {
                var step = 1f - Mathf.Exp(-openAnimSpeed * Time.unscaledDeltaTime);
                wheelOpenAnim = Mathf.MoveTowards(wheelOpenAnim, target, Mathf.Max(step, Time.unscaledDeltaTime * 4f));
                if (Mathf.Abs(wheelOpenAnim - target) < 0.005f)
                    wheelOpenAnim = target;

                if (wheelCanvasGroup != null)
                    wheelCanvasGroup.alpha = wheelOpenAnim;

                if (wheelRoot != null)
                {
                    var s = Mathf.Lerp(0.82f, 1f, wheelOpenAnim);
                    wheelRoot.localScale = Vector3.one * s;
                    if (!IsWheelOpen && wheelOpenAnim <= 0.001f)
                        wheelRoot.gameObject.SetActive(false);
                }
            }

            if (toastTimer > 0f)
            {
                toastTimer -= Time.unscaledDeltaTime;
                if (toastCanvasGroup != null)
                    toastCanvasGroup.alpha = Mathf.Clamp01(toastTimer * 2.5f);
            }
        }

        void ShowToast(string message)
        {
            if (toastLabel != null)
                toastLabel.text = message;
            toastTimer = toastDuration;
            if (toastCanvasGroup != null)
                toastCanvasGroup.alpha = 1f;
        }

        void SetWheelVisibleImmediate(bool visible)
        {
            wheelOpenAnim = visible ? 1f : 0f;
            if (wheelCanvasGroup != null)
                wheelCanvasGroup.alpha = wheelOpenAnim;
            if (wheelRoot != null)
            {
                wheelRoot.localScale = Vector3.one;
                wheelRoot.gameObject.SetActive(visible);
            }
        }

        bool IsHoldTriggerPressed()
        {
            var action = holdOpenAction.action ?? ownedHoldAction;
            if (action != null && action.IsPressed())
                return true;

            if (enableKeyboardXTest && Keyboard.current != null && Keyboard.current.xKey.isPressed)
                return true;

            return false;
        }

        void BindInputActions()
        {
            var hold = holdOpenAction.action;
            if (hold == null)
            {
                ownedHoldAction = new InputAction("HoldOpenRadial", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}");
                hold = ownedHoldAction;
            }
            if (holdOpenAction.reference == null)
                hold.Enable();

            var stick = thumbstickDirectionAction.action;
            if (stick == null)
            {
                ownedStickAction = new InputAction("LeftThumbstick", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
                stick = ownedStickAction;
            }
            if (thumbstickDirectionAction.reference == null)
                stick.Enable();
        }

        void UnbindInputActions()
        {
            var hold = holdOpenAction.action ?? ownedHoldAction;
            if (hold != null && holdOpenAction.reference == null)
                hold.Disable();

            var stick = thumbstickDirectionAction.action ?? ownedStickAction;
            if (stick != null && thumbstickDirectionAction.reference == null)
                stick.Disable();

            if (ownedHoldAction != null)
            {
                ownedHoldAction.Dispose();
                ownedHoldAction = null;
            }

            if (ownedStickAction != null)
            {
                ownedStickAction.Dispose();
                ownedStickAction = null;
            }
        }

        void ApplyOverlayMaterial()
        {
            if (overlayMaterial == null)
                return;

            var graphics = GetComponentsInChildren<Graphic>(true);
            for (var i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] is TMP_Text)
                    continue;
                graphics[i].material = overlayMaterial;
            }
        }

        void ResolveXRReferences()
        {
            if (leftControllerTransform == null)
            {
                var leftGo = GameObject.Find("Left Controller");
                if (leftGo != null)
                {
                    leftControllerTransform = leftGo.transform;
                    if (leftHaptics == null)
                        leftHaptics = leftGo.GetComponent<HapticImpulsePlayer>();
                }
            }
            else if (leftHaptics == null)
            {
                leftHaptics = leftControllerTransform.GetComponent<HapticImpulsePlayer>();
            }
        }

        Camera ResolveCamera()
        {
            if (playerCamera != null && playerCamera.isActiveAndEnabled)
                return playerCamera;

            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
                cachedCamera = Camera.main;

            return cachedCamera;
        }

        void ApplyWorldScale()
        {
            if (rootRect == null)
                return;

            var size = Mathf.Max(1f, rootRect.rect.width);
            var scale = wheelDiameterMeters / size;
            if (!Mathf.Approximately(rootRect.localScale.x, scale))
                rootRect.localScale = Vector3.one * scale;
        }

        void SendHaptic(float amplitude, float duration)
        {
            if (leftHaptics != null)
                leftHaptics.SendHapticImpulse(amplitude, duration);
        }

        /// <summary>
        /// 编辑器内预览用：设置高亮槽位状态（-1 表示中心取消）。
        /// </summary>
        public void SetPreviewHoverIndex(int index)
        {
            HoveredSlotIndex = index;
            IsWheelOpen = true;
            RefreshAllSlotsVisuals();
            UpdateCenterDisplay();
        }
    }
}
