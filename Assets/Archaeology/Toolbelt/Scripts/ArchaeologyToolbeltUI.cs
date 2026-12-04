using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Archaeology.Toolbelt
{
    public enum ToolbeltFollowMode
    {
        LazyFollow,  // VR 舒适平滑跟随（推荐，不硬锁头部）
        HeadLocked   // 固定在视野下方（仅在相机/参数变化时更新位置）
    }

    /// <summary>
    /// VR 考古工具栏 UI 主控制器：
    /// - 支持 VR 左手柄 X（上一个） / Y（下一个）切换工具，也支持射线/手势直接点击槽位
    /// - 零 GC 刷新，提供 OnToolChanged 事件供后续 3D 手持工具系统订阅
    /// </summary>
    public sealed class ArchaeologyToolbeltUI : MonoBehaviour
    {
        [Header("Tool Slots")]
        [SerializeField] List<ArchaeologyToolSlot> toolSlots = new List<ArchaeologyToolSlot>();
        [SerializeField] ArchaeologyToolType initialTool = ArchaeologyToolType.Compass;

        [Header("UI Labels & Material")]
        [SerializeField] TMP_Text currentToolLabel;
        [SerializeField] TMP_Text hintLabel;
        [SerializeField] Material overlayMaterial;

        [Header("VR Input (Left Hand X / Y)")]
        [Tooltip("默认绑定左手柄 X 键（PrimaryButton）切换上一个工具，也可改绑 InputActionReference。")]
        [SerializeField] InputActionProperty previousToolAction = new InputActionProperty(
            new InputAction("PreviousTool", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}"));

        [Tooltip("默认绑定左手柄 Y 键（SecondaryButton）切换下一个工具，也可改绑 InputActionReference。")]
        [SerializeField] InputActionProperty nextToolAction = new InputActionProperty(
            new InputAction("NextTool", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}"));

        [Tooltip("勾选后可在编辑器中用键盘逗号(,)和句号(.)快速测试切换，不与 XR Simulator 快捷键冲突。")]
        [SerializeField] bool enableKeyboardDebugKeys = true;

        [Header("VR View Placement")]
        [SerializeField] Camera playerCamera;
        [SerializeField] ToolbeltFollowMode followMode = ToolbeltFollowMode.LazyFollow;
        [SerializeField, Min(0.45f)] float distanceFromEyes = 1.05f;
        [SerializeField, Range(-0.45f, 0.1f)] float verticalOffset = -0.26f;
        [SerializeField, Min(0.2f)] float toolbarWidth = 0.56f;
        [SerializeField, Range(0f, 35f)] float lazyFollowAngleThreshold = 18f;
        [SerializeField, Range(1f, 20f)] float lazyFollowSpeed = 7f;
        [SerializeField, Range(0f, 25f)] float upwardTiltDegrees = 10f;

        public event Action<ArchaeologyToolType> OnToolChanged;

        public ArchaeologyToolType CurrentTool { get; private set; }
        public int CurrentIndex { get; private set; } = -1;

        Canvas toolbarCanvas;
        RectTransform toolbarRect;
        Camera cachedCamera;
        float lastFov = -1f;
        float lastAspect = -1f;
        bool lastStereo;
        bool hasLazyAnchor;
        Vector3 lazyForward = Vector3.forward;

        InputAction ownedPrevAction;
        InputAction ownedNextAction;

        public void ConfigureReferences(
            List<ArchaeologyToolSlot> slots,
            TMP_Text activeToolLabel,
            TMP_Text controlHintLabel,
            Material uiOverlayMat)
        {
            toolSlots = slots ?? new List<ArchaeologyToolSlot>();
            currentToolLabel = activeToolLabel;
            hintLabel = controlHintLabel;
            overlayMaterial = uiOverlayMat;
        }

        void Awake()
        {
            toolbarCanvas = GetComponent<Canvas>();
            toolbarRect = GetComponent<RectTransform>();

            ApplyOverlayMaterial();

            if (toolSlots == null || toolSlots.Count == 0)
            {
                toolSlots = new List<ArchaeologyToolSlot>();
                GetComponentsInChildren(true, toolSlots);
            }

            for (var i = 0; i < toolSlots.Count; i++)
            {
                if (toolSlots[i] != null)
                    toolSlots[i].Bind(HandleSlotClicked);
            }

            if (!SelectTool(initialTool, false) && toolSlots.Count > 0)
                SelectIndex(0, false);
        }

        void OnEnable()
        {
            BindInputActions();
            hasLazyAnchor = false;
            lastFov = -1f;
        }

        void OnDisable()
        {
            UnbindInputActions();
        }

        void Update()
        {
            if (!enableKeyboardDebugKeys || Keyboard.current == null)
                return;

            if (Keyboard.current.commaKey.wasPressedThisFrame)
                SelectPreviousTool();
            else if (Keyboard.current.periodKey.wasPressedThisFrame)
                SelectNextTool();
        }

        void LateUpdate()
        {
            var cam = ResolveCamera();
            if (cam == null || toolbarRect == null)
                return;

            if (followMode == ToolbeltFollowMode.HeadLocked)
                UpdateHeadLockedPlacement(cam);
            else
                UpdateLazyFollowPlacement(cam);
        }

        public bool SelectTool(ArchaeologyToolType toolType, bool notify = true)
        {
            for (var i = 0; i < toolSlots.Count; i++)
            {
                if (toolSlots[i] != null && toolSlots[i].ToolType == toolType)
                {
                    SelectIndex(i, notify);
                    return true;
                }
            }
            return false;
        }

        public void SelectPreviousTool()
        {
            if (toolSlots == null || toolSlots.Count == 0)
                return;

            var nextIndex = CurrentIndex <= 0 ? toolSlots.Count - 1 : CurrentIndex - 1;
            SelectIndex(nextIndex, true);
        }

        public void SelectNextTool()
        {
            if (toolSlots == null || toolSlots.Count == 0)
                return;

            var nextIndex = CurrentIndex < 0 ? 0 : (CurrentIndex + 1) % toolSlots.Count;
            SelectIndex(nextIndex, true);
        }

        void SelectIndex(int index, bool notify)
        {
            if (toolSlots == null || index < 0 || index >= toolSlots.Count)
                return;

            var target = toolSlots[index];
            if (target == null)
                return;

            var changed = CurrentIndex != index || CurrentTool != target.ToolType;
            CurrentIndex = index;
            CurrentTool = target.ToolType;
            RefreshVisuals();

            if (notify && changed)
                OnToolChanged?.Invoke(CurrentTool);
        }

        void HandleSlotClicked(ArchaeologyToolSlot slot)
        {
            var index = toolSlots.IndexOf(slot);
            if (index >= 0)
                SelectIndex(index, true);
        }

        void RefreshVisuals()
        {
            ArchaeologyToolSlot activeSlot = null;
            for (var i = 0; i < toolSlots.Count; i++)
            {
                var slot = toolSlots[i];
                if (slot == null)
                    continue;

                var isSelected = i == CurrentIndex;
                slot.SetSelected(isSelected);
                if (isSelected)
                    activeSlot = slot;
            }

            if (currentToolLabel != null)
            {
                currentToolLabel.text = activeSlot != null
                    ? $"当前工具：{activeSlot.DisplayName}"
                    : "当前工具：未选择";
            }

            if (hintLabel != null)
            {
                hintLabel.text = "左手 X 上一个  ·  Y 下一个  ·  或射线点击";
            }
        }

        void ApplyOverlayMaterial()
        {
            if (overlayMaterial == null)
                return;

            var graphics = GetComponentsInChildren<Graphic>(true);
            for (var i = 0; i < graphics.Length; i++)
            {
                var g = graphics[i];
                // 仅给非 TMP 图形（背景、边框、矢量图标）应用 UI Overlay 材质，TMP 文本保留自带 SDF Overlay 材质
                if (g is TMP_Text)
                    continue;
                g.material = overlayMaterial;
            }
        }

        void BindInputActions()
        {
            var prev = previousToolAction.action;
            if (prev == null)
            {
                ownedPrevAction = new InputAction("PreviousTool", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}");
                prev = ownedPrevAction;
            }

            var next = nextToolAction.action;
            if (next == null)
            {
                ownedNextAction = new InputAction("NextTool", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
                next = ownedNextAction;
            }

            prev.performed += OnPreviousPerformed;
            next.performed += OnNextPerformed;

            if (previousToolAction.reference == null)
                prev.Enable();
            if (nextToolAction.reference == null)
                next.Enable();
        }

        void UnbindInputActions()
        {
            var prev = previousToolAction.action ?? ownedPrevAction;
            if (prev != null)
            {
                prev.performed -= OnPreviousPerformed;
                if (previousToolAction.reference == null)
                    prev.Disable();
            }

            var next = nextToolAction.action ?? ownedNextAction;
            if (next != null)
            {
                next.performed -= OnNextPerformed;
                if (nextToolAction.reference == null)
                    next.Disable();
            }

            if (ownedPrevAction != null)
            {
                ownedPrevAction.Dispose();
                ownedPrevAction = null;
            }

            if (ownedNextAction != null)
            {
                ownedNextAction.Dispose();
                ownedNextAction = null;
            }
        }

        void OnPreviousPerformed(InputAction.CallbackContext _) => SelectPreviousTool();
        void OnNextPerformed(InputAction.CallbackContext _) => SelectNextTool();

        Camera ResolveCamera()
        {
            if (playerCamera != null && playerCamera.isActiveAndEnabled)
                return playerCamera;

            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
                cachedCamera = Camera.main;

            return cachedCamera;
        }

        void UpdateHeadLockedPlacement(Camera cam)
        {
            if (transform.parent != cam.transform)
            {
                transform.SetParent(cam.transform, false);
                if (toolbarCanvas != null)
                    toolbarCanvas.worldCamera = cam;
                lastFov = -1f;
            }

            if (Mathf.Approximately(lastFov, cam.fieldOfView) &&
                Mathf.Approximately(lastAspect, cam.aspect) &&
                lastStereo == cam.stereoEnabled)
            {
                return;
            }

            lastFov = cam.fieldOfView;
            lastAspect = cam.aspect;
            lastStereo = cam.stereoEnabled;

            ApplyWorldScale();
            toolbarRect.localPosition = new Vector3(0f, verticalOffset, distanceFromEyes);
            toolbarRect.localRotation = Quaternion.Euler(upwardTiltDegrees, 0f, 0f);
        }

        void UpdateLazyFollowPlacement(Camera cam)
        {
            if (transform.parent != null)
                transform.SetParent(null, true);

            if (toolbarCanvas != null && toolbarCanvas.worldCamera != cam)
                toolbarCanvas.worldCamera = cam;

            ApplyWorldScale();

            var camPos = cam.transform.position;
            var flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.0001f)
                flatForward = Vector3.forward;
            else
                flatForward.Normalize();

            if (!hasLazyAnchor)
            {
                lazyForward = flatForward;
                hasLazyAnchor = true;
                SnapToAnchor(camPos, lazyForward);
                return;
            }

            var angle = Vector3.Angle(lazyForward, flatForward);
            if (angle > lazyFollowAngleThreshold)
            {
                var step = 1f - Mathf.Exp(-lazyFollowSpeed * Time.deltaTime);
                lazyForward = Vector3.Slerp(lazyForward, flatForward, step).normalized;
            }

            var targetPos = camPos + lazyForward * distanceFromEyes + Vector3.up * verticalOffset;
            var targetRot = Quaternion.LookRotation(lazyForward, Vector3.up) * Quaternion.Euler(upwardTiltDegrees, 0f, 0f);

            var posLerp = 1f - Mathf.Exp(-lazyFollowSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPos, posLerp);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, posLerp);
        }

        void SnapToAnchor(Vector3 camPos, Vector3 forward)
        {
            transform.position = camPos + forward * distanceFromEyes + Vector3.up * verticalOffset;
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(upwardTiltDegrees, 0f, 0f);
        }

        void ApplyWorldScale()
        {
            var rectWidth = Mathf.Max(1f, toolbarRect.rect.width);
            var scale = toolbarWidth / rectWidth;
            if (!Mathf.Approximately(toolbarRect.localScale.x, scale))
                toolbarRect.localScale = Vector3.one * scale;
        }
    }
}
