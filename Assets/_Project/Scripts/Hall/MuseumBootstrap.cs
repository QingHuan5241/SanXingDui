using UnityEngine;

namespace ArchaeologyMuseum
{
    public sealed class MuseumBootstrap : MonoBehaviour
    {
        [SerializeField] MuseumSystem museumSystem;
        [SerializeField] Transform playerOrigin;

        void Awake()
        {
            if (museumSystem == null)
            {
                var systemObject = new GameObject("Museum System");
                museumSystem = systemObject.AddComponent<MuseumSystem>();
            }

            if (playerOrigin == null)
            {
                var origin = FindObjectOfType<Unity.XR.CoreUtils.XROrigin>();
                if (origin != null)
                    playerOrigin = origin.transform;
            }
        }
    }
}
