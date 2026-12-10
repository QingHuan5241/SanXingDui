using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ArchaeologyMuseum
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class MuseumDisplayCaseCover : MonoBehaviour
    {
        static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        static readonly int EmissionColorPropertyId = Shader.PropertyToID("_EmissionColor");

        [Header("Links")]
        [SerializeField] MuseumExhibit linkedExhibit;
        [SerializeField] Transform homeAnchor;
        [SerializeField] Renderer[] highlightRenderers;

        [Header("Placement & Snap Back")]
        [SerializeField] float removedDistanceThreshold = 0.18f;
        [SerializeField] float snapReturnDistance = 0.45f;
        [SerializeField] float snapReturnSpeed = 10f;
        [SerializeField] float minHeightBeforeReset = -1.5f;
        [SerializeField] bool useGravityWhenPlacedAside = true;

        [Header("Visual Feedback")]
        [SerializeField] Color hoverFrameColor = new Color(0.95f, 0.78f, 0.35f, 1f);
        [SerializeField] Color grabFrameColor = new Color(1f, 0.88f, 0.48f, 1f);
        [SerializeField] Color hoverEmissionColor = new Color(0.28f, 0.2f, 0.05f, 1f);
        [SerializeField] Color grabEmissionColor = new Color(0.45f, 0.32f, 0.08f, 1f);

        Rigidbody body;
        XRGrabInteractable grabInteractable;
        MaterialPropertyBlock propertyBlock;

        Vector3 homePosition;
        Quaternion homeRotation;
        bool isReturningHome;
        bool isGrabbed;
        bool isHovered;
        bool isRemoved;

        public MuseumExhibit LinkedExhibit => linkedExhibit;
        public bool IsGrabbed => isGrabbed;
        public bool IsRemoved => isRemoved;

        public event Action<MuseumDisplayCaseCover, bool> RemovedStateChanged;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            grabInteractable = GetComponent<XRGrabInteractable>();
            propertyBlock = new MaterialPropertyBlock();

            CacheHomePose();
            ConfigurePhysicsAndGrab();

            grabInteractable.hoverEntered.AddListener(HandleHoverEntered);
            grabInteractable.hoverExited.AddListener(HandleHoverExited);
            grabInteractable.selectEntered.AddListener(HandleSelectEntered);
            grabInteractable.selectExited.AddListener(HandleSelectExited);

            LockOnPedestalImmediate();
            UpdateVisualState();
        }

        void OnDestroy()
        {
            if (grabInteractable == null)
                return;

            grabInteractable.hoverEntered.RemoveListener(HandleHoverEntered);
            grabInteractable.hoverExited.RemoveListener(HandleHoverExited);
            grabInteractable.selectEntered.RemoveListener(HandleSelectEntered);
            grabInteractable.selectExited.RemoveListener(HandleSelectExited);
        }

        void Update()
        {
            if (isReturningHome)
            {
                StepReturnHome();
                return;
            }

            if (transform.position.y < minHeightBeforeReset && !isGrabbed)
            {
                ResetToPedestal(true);
                return;
            }

            if (isGrabbed)
            {
                var distance = Vector3.Distance(transform.position, GetHomePosition());
                if (distance >= removedDistanceThreshold)
                    SetRemovedState(true);
            }
        }

        public void Configure(MuseumExhibit exhibit, Renderer[] frameRenderers, Transform anchor = null)
        {
            linkedExhibit = exhibit;
            highlightRenderers = frameRenderers;
            homeAnchor = anchor;
        }

        public void ConfigureDistances(float removedThreshold, float snapDistance)
        {
            removedDistanceThreshold = Mathf.Max(0.1f, removedThreshold);
            snapReturnDistance = Mathf.Max(0.3f, snapDistance);
        }

        public void ResetToPedestal(bool immediate = false)
        {
            if (immediate)
            {
                LockOnPedestalImmediate();
                SetRemovedState(false);
                UpdateVisualState();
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
            body.mass = 1.5f;
            body.drag = 2.5f;
            body.angularDrag = 4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            grabInteractable.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grabInteractable.useDynamicAttach = true;
            grabInteractable.throwOnDetach = false;
            grabInteractable.trackPosition = true;
            grabInteractable.trackRotation = true;
            grabInteractable.smoothPosition = true;
            grabInteractable.smoothRotation = true;
            grabInteractable.retainTransformParent = true;
        }

        void HandleHoverEntered(HoverEnterEventArgs _)
        {
            isHovered = true;
            UpdateVisualState();
        }

        void HandleHoverExited(HoverExitEventArgs _)
        {
            isHovered = grabInteractable != null && grabInteractable.isHovered;
            UpdateVisualState();
        }

        void HandleSelectEntered(SelectEnterEventArgs _)
        {
            isGrabbed = true;
            isReturningHome = false;
            body.isKinematic = false;
            body.useGravity = false;
            SetBodyVelocity(Vector3.zero, Vector3.zero);
            UpdateVisualState();
        }

        void HandleSelectExited(SelectExitEventArgs _)
        {
            isGrabbed = grabInteractable != null && grabInteractable.isSelected;
            if (isGrabbed)
                return;

            var distance = Vector3.Distance(transform.position, GetHomePosition());
            if (distance <= snapReturnDistance)
            {
                ResetToPedestal(false);
            }
            else
            {
                isReturningHome = false;
                SetBodyVelocity(Vector3.zero, Vector3.zero);
                body.isKinematic = !useGravityWhenPlacedAside;
                body.useGravity = useGravityWhenPlacedAside;
                SetRemovedState(true);
            }

            UpdateVisualState();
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
                SetRemovedState(false);
            }
        }

        void LockOnPedestalImmediate()
        {
            isReturningHome = false;
            if (body != null)
            {
                SetBodyVelocity(Vector3.zero, Vector3.zero);
                body.useGravity = false;
                body.isKinematic = true;
            }

            transform.SetPositionAndRotation(GetHomePosition(), GetHomeRotation());
        }

        void SetRemovedState(bool removed)
        {
            if (isRemoved == removed)
                return;

            isRemoved = removed;
            var exhibitId = linkedExhibit != null && linkedExhibit.Data != null
                ? linkedExhibit.Data.ExhibitId
                : name;
            Debug.Log($"[Museum] Display cover {(isRemoved ? "removed" : "replaced")} for {exhibitId}");
            RemovedStateChanged?.Invoke(this, isRemoved);
        }

        void UpdateVisualState()
        {
            if (highlightRenderers == null || highlightRenderers.Length == 0)
                return;

            if (!isGrabbed && !isHovered)
            {
                for (var i = 0; i < highlightRenderers.Length; i++)
                {
                    if (highlightRenderers[i] != null)
                        highlightRenderers[i].SetPropertyBlock(null);
                }
                return;
            }

            var color = isGrabbed ? grabFrameColor : hoverFrameColor;
            var emission = isGrabbed ? grabEmissionColor : hoverEmissionColor;

            for (var i = 0; i < highlightRenderers.Length; i++)
            {
                var targetRenderer = highlightRenderers[i];
                if (targetRenderer == null)
                    continue;

                targetRenderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(BaseColorPropertyId, color);
                propertyBlock.SetColor(ColorPropertyId, color);
                propertyBlock.SetColor(EmissionColorPropertyId, emission);
                targetRenderer.SetPropertyBlock(propertyBlock);
            }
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
