using UnityEngine;

namespace ArchaeologyMuseum
{
    [RequireComponent(typeof(Collider))]
    public sealed class MuseumZone : MonoBehaviour
    {
        [SerializeField] string zoneId = "MainGallery";

        public string ZoneId => zoneId;

        void Reset()
        {
            var trigger = GetComponent<Collider>();
            trigger.isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (!IsPlayer(other) || MuseumSystem.Instance == null)
                return;
            MuseumSystem.Instance.EnterZone(zoneId);
        }

        void OnTriggerExit(Collider other)
        {
            if (!IsPlayer(other) || MuseumSystem.Instance == null)
                return;
            MuseumSystem.Instance.ExitZone(zoneId);
        }

        static bool IsPlayer(Collider other)
        {
            return other.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() != null ||
                   other.CompareTag("MainCamera") ||
                   other.CompareTag("Player");
        }

        public void Configure(string id)
        {
            zoneId = id;
        }
    }
}
