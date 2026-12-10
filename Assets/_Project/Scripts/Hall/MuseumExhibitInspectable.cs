using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace ArchaeologyMuseum
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(XRGrabInteractable))]
    [RequireComponent(typeof(MuseumExhibit))]
    public sealed class MuseumExhibitInspectable : XRBaseGrabTransformer
    {
        [Header("Links")]
        [SerializeField] Transform homeAnchor;

        [Header("Inspect Rotation")]
        [SerializeField] float stickRotationSpeed = 110f;
        [SerializeField] float inputDeadzone = 0.15f;
        [SerializeField] bool allowKeyboardDebugRotation = true;
        [SerializeField] bool lockWhileCoverClosed = true;

        [Header("Smart Placement & Return")]
        [SerializeField] bool alwaysReturnOnRelease = false;
        [SerializeField] float snapReturnDistance = 0.45f;
        [SerializeField] float snapReturnSpeed = 10f;
        [SerializeField] bool useGravityWhenPlacedAside = true;
        [SerializeField] float maxDistanceFromPedestal = 8f;
        [SerializeField] float minHeightBeforeReset = -1.5f;

        Rigidbody body;
        XRGrabInteractable grabInteractable;
        MuseumExhibit exhibit;
        MuseumDisplayCaseCover boundCover;
        Camera viewerCamera;

        InputAction leftThumbstickAction;
        InputAction rightThumbstickAction;

        Vector3 homePosition;
        Quaternion homeRotation;
        Quaternion inspectionLocalRotation = Quaternion.identity;
        bool isGrabbed;
        bool isReturningHome;
        bool isOnPedestal = true;

        protected override RegistrationMode registrationMode => RegistrationMode.None;

        public bool IsGrabbed => isGrabbed;
        public bool IsOnPedestal => isOnPedestal;
        public bool IsPlacedAside => !isGrabbed && !isReturningHome && !isOnPedestal;
        public bool IsLockedByCover => lockWhileCoverClosed && isOnPedestal && exhibit != null && exhibit.IsProtectedByCover;

        public event Action<MuseumExhibitInspectable, bool> PedestalStateChanged;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            grabInteractable = GetComponent<XRGrabInteractable>();
            exhibit = GetComponent<MuseumExhibit>();

            CacheHomePose();
            ConfigurePhysicsAndGrab();
            SetupInputActions();

            grabInteractable.selectEntered.AddListener(HandleSelectEntered);
            grabInteractable.selectExited.AddListener(HandleSelectExited);

            LockOnPedestalImmediate();
        }

        protected override void Start()
        {
            base.Start();
            EnsureGrabTransformerOrder();
            BindCoverEvents();
            RefreshInteractionLock();
        }

        void OnEnable()
        {
            leftThumbstickAction?.Enable();
            rightThumbstickAction?.Enable();
            BindCoverEvents();
            RefreshInteractionLock();
        }

        void OnDisable()
        {
            leftThumbstickAction?.Disable();
            rightThumbstickAction?.Disable();
            UnbindCoverEvents();
        }

        protected override void OnDestroy()
        {
            UnbindCoverEvents();

            if (grabInteractable != null)
            {
                grabInteractable.selectEntered.RemoveListener(HandleSelectEntered);
                grabInteractable.selectExited.RemoveListener(HandleSelectExited);
            }

            leftThumbstickAction?.Dispose();
            rightThumbstickAction?.Dispose();

            base.OnDestroy();
        }

        void Update()
        {
            if (isReturningHome)
            {
                StepReturnHome();
                return;
            }

            if (!isGrabbed && !isOnPedestal)
            {
                if (transform.position.y < minHeightBeforeReset)
                {
                    ReturnToPedestal(true);
                    return;
                }

                if (maxDistanceFromPedestal > 0f &&
                    Vector3.Distance(transform.position, GetHomePosition()) > maxDistanceFromPedestal)
                {
                    ReturnToPedestal(false);
                }
            }
        }

        public override void OnGrab(XRGrabInteractable interactable)
        {
            base.OnGrab(interactable);
            inspectionLocalRotation = Quaternion.identity;
            EnsureViewerCamera();
        }

        public override void Process(
            XRGrabInteractable interactable,
            XRInteractionUpdateOrder.UpdatePhase updatePhase,
            ref Pose targetPose,
            ref Vector3 localScale)
        {
            if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic &&
                updatePhase != XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender)
            {
                return;
            }

            if (updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic)
            {
                var input = ReadRotationInput();
                if (input.sqrMagnitude > inputDeadzone * inputDeadzone)
                {
                    EnsureViewerCamera();
                    var yawDelta = -input.x * stickRotationSpeed * Time.deltaTime;
                    var pitchDelta = input.y * stickRotationSpeed * Time.deltaTime;

                    var currentWorldRotation = targetPose.rotation * inspectionLocalRotation;
                    var pitchAxis = viewerCamera != null ? viewerCamera.transform.right : Vector3.right;
                    var yawRotation = Quaternion.AngleAxis(yawDelta, Vector3.up);
                    var pitchRotation = Quaternion.AngleAxis(pitchDelta, pitchAxis);

                    var desiredWorldRotation = yawRotation * pitchRotation * currentWorldRotation;
                    inspectionLocalRotation = Quaternion.Inverse(targetPose.rotation) * desiredWorldRotation;
                }
            }

            targetPose.rotation = targetPose.rotation * inspectionLocalRotation;
        }

        public void Configure(Transform anchor)
        {
            homeAnchor = anchor;
        }

        public void ConfigureReturnDistances(float snapDistance, float maxDistance = 16f)
        {
            snapReturnDistance = Mathf.Max(0.3f, snapDistance);
            maxDistanceFromPedestal = Mathf.Max(6f, maxDistance);
        }

        public void ReturnToPedestal(bool immediate = false)
        {
            if (immediate)
            {
                LockOnPedestalImmediate();
                RefreshInteractionLock();
                return;
            }

            isReturningHome = true;
            SetBodyVelocity(Vector3.zero, Vector3.zero);
            body.useGravity = false;
            body.isKinematic = true;
        }

        void CacheHomePose()
        {
            if (homeAnchor != null)
            {
                homePosition = homeAnchor.position;
                homeRotation = homeAnchor.rotation;
            }
            else
            {
                homePosition = transform.position;
                homeRotation = transform.rotation;
            }
        }

        Vector3 GetHomePosition()
        {
            return homeAnchor != null ? homeAnchor.position : homePosition;
        }

        Quaternion GetHomeRotation()
        {
            return homeAnchor != null ? homeAnchor.rotation : homeRotation;
        }

        void ConfigurePhysicsAndGrab()
        {
            body.mass = 0.8f;
            body.drag = 3f;
            body.angularDrag = 4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            grabInteractable.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grabInteractable.selectMode = InteractableSelectMode.Multiple;
            grabInteractable.useDynamicAttach = true;
            grabInteractable.throwOnDetach = false;
            grabInteractable.trackPosition = true;
            grabInteractable.trackRotation = true;
            grabInteractable.smoothPosition = true;
            grabInteractable.smoothRotation = true;
            grabInteractable.retainTransformParent = true;
        }

        void EnsureGrabTransformerOrder()
        {
            if (grabInteractable == null)
                return;

            var generalTransformer = GetComponent<XRGeneralGrabTransformer>();
            if (generalTransformer == null)
                generalTransformer = gameObject.AddComponent<XRGeneralGrabTransformer>();

            generalTransformer.allowOneHandedScaling = false;
            generalTransformer.allowTwoHandedScaling = false;

            if (!HasSingleTransformer(generalTransformer))
                grabInteractable.AddSingleGrabTransformer(generalTransformer);
            if (!HasMultipleTransformer(generalTransformer))
                grabInteractable.AddMultipleGrabTransformer(generalTransformer);

            if (!HasSingleTransformer(this))
                grabInteractable.AddSingleGrabTransformer(this);
            if (!HasMultipleTransformer(this))
                grabInteractable.AddMultipleGrabTransformer(this);
        }

        bool HasSingleTransformer(IXRGrabTransformer transformer)
        {
            for (var i = 0; i < grabInteractable.singleGrabTransformersCount; i++)
            {
                if (ReferenceEquals(grabInteractable.GetSingleGrabTransformerAt(i), transformer))
                    return true;
            }
            return false;
        }

        bool HasMultipleTransformer(IXRGrabTransformer transformer)
        {
            for (var i = 0; i < grabInteractable.multipleGrabTransformersCount; i++)
            {
                if (ReferenceEquals(grabInteractable.GetMultipleGrabTransformerAt(i), transformer))
                    return true;
            }
            return false;
        }

        void SetupInputActions()
        {
            leftThumbstickAction = new InputAction("ExhibitInspectLeftStick", InputActionType.Value);
            leftThumbstickAction.AddBinding("<XRController>{LeftHand}/thumbstick");
            leftThumbstickAction.AddBinding("<XRController>{LeftHand}/primary2DAxis");

            rightThumbstickAction = new InputAction("ExhibitInspectRightStick", InputActionType.Value);
            rightThumbstickAction.AddBinding("<XRController>{RightHand}/thumbstick");
            rightThumbstickAction.AddBinding("<XRController>{RightHand}/primary2DAxis");
        }

        Vector2 ReadRotationInput()
        {
            var left = leftThumbstickAction != null ? leftThumbstickAction.ReadValue<Vector2>() : Vector2.zero;
            var right = rightThumbstickAction != null ? rightThumbstickAction.ReadValue<Vector2>() : Vector2.zero;
            var result = right.sqrMagnitude >= left.sqrMagnitude ? right : left;

            if (result.sqrMagnitude > inputDeadzone * inputDeadzone)
                return result;

            if (!allowKeyboardDebugRotation || Keyboard.current == null)
                return Vector2.zero;

            var keyboard = Keyboard.current;
            var x = 0f;
            var y = 0f;
            if (keyboard.leftArrowKey.isPressed || keyboard.qKey.isPressed)
                x -= 1f;
            if (keyboard.rightArrowKey.isPressed || keyboard.eKey.isPressed)
                x += 1f;
            if (keyboard.upArrowKey.isPressed)
                y += 1f;
            if (keyboard.downArrowKey.isPressed)
                y -= 1f;

            return new Vector2(x, y);
        }

        void BindCoverEvents()
        {
            var targetCover = exhibit != null ? exhibit.ProtectiveCover : null;
            if (boundCover == targetCover)
                return;

            UnbindCoverEvents();
            boundCover = targetCover;
            if (boundCover != null)
                boundCover.RemovedStateChanged += HandleCoverRemovedStateChanged;
        }

        void UnbindCoverEvents()
        {
            if (boundCover != null)
            {
                boundCover.RemovedStateChanged -= HandleCoverRemovedStateChanged;
                boundCover = null;
            }
        }

        void HandleCoverRemovedStateChanged(MuseumDisplayCaseCover _, bool __)
        {
            RefreshInteractionLock();
        }

        void RefreshInteractionLock()
        {
            if (grabInteractable == null)
                return;

            if (isGrabbed)
                return;

            grabInteractable.enabled = !IsLockedByCover;
        }

        void HandleSelectEntered(SelectEnterEventArgs _)
        {
            isGrabbed = true;
            isReturningHome = false;
            SetOnPedestalState(false);
            body.isKinematic = false;
            body.useGravity = false;
            SetBodyVelocity(Vector3.zero, Vector3.zero);
        }

        void HandleSelectExited(SelectExitEventArgs _)
        {
            isGrabbed = grabInteractable != null && grabInteractable.isSelected;
            if (isGrabbed)
                return;

            inspectionLocalRotation = Quaternion.identity;

            var distance = Vector3.Distance(transform.position, GetHomePosition());
            var shouldReturn = alwaysReturnOnRelease || distance <= snapReturnDistance;
            if (shouldReturn)
            {
                ReturnToPedestal(false);
            }
            else
            {
                isReturningHome = false;
                SetOnPedestalState(false);
                SetBodyVelocity(Vector3.zero, Vector3.zero);
                body.isKinematic = !useGravityWhenPlacedAside;
                body.useGravity = useGravityWhenPlacedAside;
                RefreshInteractionLock();
            }
        }

        void StepReturnHome()
        {
            var targetPos = GetHomePosition();
            var targetRot = GetHomeRotation();
            var t = 1f - Mathf.Exp(-snapReturnSpeed * Time.deltaTime);

            transform.position = Vector3.Lerp(transform.position, targetPos, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, t);

            if (Vector3.Distance(transform.position, targetPos) <= 0.005f &&
                Quaternion.Angle(transform.rotation, targetRot) <= 0.5f)
            {
                LockOnPedestalImmediate();
                RefreshInteractionLock();
            }
        }

        void LockOnPedestalImmediate()
        {
            isReturningHome = false;
            inspectionLocalRotation = Quaternion.identity;

            if (body != null)
            {
                SetBodyVelocity(Vector3.zero, Vector3.zero);
                body.useGravity = false;
                body.isKinematic = true;
            }

            transform.SetPositionAndRotation(GetHomePosition(), GetHomeRotation());
            SetOnPedestalState(true);
        }

        void SetOnPedestalState(bool onPedestal)
        {
            if (isOnPedestal == onPedestal)
                return;

            isOnPedestal = onPedestal;
            var exhibitId = exhibit != null && exhibit.Data != null ? exhibit.Data.ExhibitId : name;
            Debug.Log($"[Museum] Exhibit {(isOnPedestal ? "returned to pedestal" : "picked up / placed aside")}: {exhibitId}");
            PedestalStateChanged?.Invoke(this, isOnPedestal);
        }

        void EnsureViewerCamera()
        {
            if (viewerCamera != null)
                return;

            viewerCamera = Camera.main;
            if (viewerCamera == null)
                viewerCamera = FindObjectOfType<Camera>();
        }

        void SetBodyVelocity(Vector3 linearVelocity, Vector3 angularVelocity)
        {
            if (body == null || body.isKinematic)
                return;

#if UNITY_2023_3_OR_NEWER
            body.linearVelocity = linearVelocity;
#else
            body.velocity = linearVelocity;
#endif
            body.angularVelocity = angularVelocity;
        }
    }
}
