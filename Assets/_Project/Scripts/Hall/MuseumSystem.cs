using System.Collections.Generic;
using UnityEngine;

namespace ArchaeologyMuseum
{
    public sealed class MuseumSystem : MonoBehaviour
    {
        public static MuseumSystem Instance { get; private set; }

        [SerializeField] MuseumVisitLogger visitLogger;
        [SerializeField] AudioSource narrationSource;
        [SerializeField] MuseumInfoPanel infoPanel;
        readonly HashSet<string> visitedExhibits = new HashSet<string>();
        string currentZoneId;

        public MuseumVisitLogger VisitLogger => visitLogger;
        public string CurrentZoneId => currentZoneId;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (visitLogger == null)
                visitLogger = GetComponent<MuseumVisitLogger>() ?? gameObject.AddComponent<MuseumVisitLogger>();
            if (narrationSource == null)
            {
                narrationSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
                narrationSource.playOnAwake = false;
                narrationSource.spatialBlend = 0f;
            }
            if (infoPanel == null)
                infoPanel = GetComponent<MuseumInfoPanel>() ?? gameObject.AddComponent<MuseumInfoPanel>();
        }

        public void EnterZone(string zoneId)
        {
            if (currentZoneId == zoneId)
                return;

            if (!string.IsNullOrEmpty(currentZoneId))
                visitLogger.RecordZoneExited(currentZoneId);

            currentZoneId = zoneId;
            visitLogger.RecordZoneEntered(zoneId);
        }

        public void ExitZone(string zoneId)
        {
            if (currentZoneId != zoneId)
                return;

            visitLogger.RecordZoneExited(zoneId);
            currentZoneId = string.Empty;
        }

        public void VisitExhibit(MuseumExhibit exhibit)
        {
            if (exhibit == null || exhibit.Data == null)
                return;

            var id = exhibit.Data.ExhibitId;
            if (visitedExhibits.Add(id))
                visitLogger.RecordExhibitVisited(id, exhibit.ZoneId);
        }

        public void PlayNarration(MuseumExhibit exhibit)
        {
            if (exhibit == null || exhibit.Data == null)
                return;

            VisitExhibit(exhibit);
            visitLogger.RecordNarrationPlayed(exhibit.Data.ExhibitId, exhibit.ZoneId);
            infoPanel.Show(exhibit);

            if (exhibit.Data.Narration == null)
            {
                Debug.Log($"[Museum] No narration clip assigned for {exhibit.Data.ExhibitId}.");
                return;
            }

            narrationSource.Stop();
            narrationSource.clip = exhibit.Data.Narration;
            narrationSource.Play();
        }

        public bool HasVisited(string exhibitId)
        {
            return visitedExhibits.Contains(exhibitId);
        }
    }
}
