using Unity.XR.CoreUtils;
using UnityEngine;

namespace ArchaeologyMuseum
{
    /// <summary>
    /// Keeps the VR player (including room-scale head movement and locomotion)
    /// strictly inside the enclosed museum gallery boundaries.
    /// </summary>
    public sealed class MuseumPlayerBoundary : MonoBehaviour
    {
        [Header("Playable Interior Bounds (World Space)")]
        [SerializeField] Vector3 boundsCenter = new Vector3(0f, 2.5f, 6f);
        [SerializeField] Vector3 boundsSize = new Vector3(15.2f, 5f, 15.2f);
        [SerializeField] float wallPadding = 0.35f;

        [Header("References (Auto-Detected If Empty)")]
        [SerializeField] XROrigin xrOrigin;
        [SerializeField] Camera headCamera;

        CharacterController characterController;

        public void Configure(Vector3 center, Vector3 interiorSize, float padding = 0.35f)
        {
            boundsCenter = center;
            boundsSize = interiorSize;
            wallPadding = Mathf.Max(0.1f, padding);
        }

        void Awake()
        {
            ResolvePlayerReferences();
        }

        void LateUpdate()
        {
            if (xrOrigin == null)
            {
                ResolvePlayerReferences();
                if (xrOrigin == null)
                    return;
            }

            if (headCamera == null)
                headCamera = xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;

            var minX = boundsCenter.x - boundsSize.x * 0.5f + wallPadding;
            var maxX = boundsCenter.x + boundsSize.x * 0.5f - wallPadding;
            var minZ = boundsCenter.z - boundsSize.z * 0.5f + wallPadding;
            var maxZ = boundsCenter.z + boundsSize.z * 0.5f - wallPadding;

            if (minX >= maxX || minZ >= maxZ)
                return;

            var referencePos = headCamera != null ? headCamera.transform.position : xrOrigin.transform.position;
            var clampedX = Mathf.Clamp(referencePos.x, minX, maxX);
            var clampedZ = Mathf.Clamp(referencePos.z, minZ, maxZ);

            var deltaX = clampedX - referencePos.x;
            var deltaZ = clampedZ - referencePos.z;

            if (Mathf.Abs(deltaX) > 0.0001f || Mathf.Abs(deltaZ) > 0.0001f)
            {
                var correction = new Vector3(deltaX, 0f, deltaZ);
                if (characterController != null && characterController.enabled)
                {
                    characterController.enabled = false;
                    xrOrigin.transform.position += correction;
                    characterController.enabled = true;
                }
                else
                {
                    xrOrigin.transform.position += correction;
                }
            }
        }

        void ResolvePlayerReferences()
        {
            if (xrOrigin == null)
                xrOrigin = FindObjectOfType<XROrigin>();

            if (xrOrigin != null)
            {
                characterController = xrOrigin.GetComponent<CharacterController>();
                if (headCamera == null)
                    headCamera = xrOrigin.Camera;
            }

            if (headCamera == null)
                headCamera = Camera.main;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.8f);
            var innerSize = new Vector3(
                Mathf.Max(0.1f, boundsSize.x - wallPadding * 2f),
                Mathf.Max(0.1f, boundsSize.y),
                Mathf.Max(0.1f, boundsSize.z - wallPadding * 2f));
            Gizmos.DrawWireCube(boundsCenter, innerSize);
        }
    }
}
