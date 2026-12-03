using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArchaeologyMuseum
{
    public sealed class MuseumVisitLogger : MonoBehaviour
    {
        [Serializable]
        public struct VisitEvent
        {
            public string eventType;
            public string exhibitId;
            public string zoneId;
            public string timestampUtc;
        }

        readonly List<VisitEvent> events = new List<VisitEvent>();

        public IReadOnlyList<VisitEvent> Events => events;

        public void RecordZoneEntered(string zoneId)
        {
            Record("zone_entered", string.Empty, zoneId);
        }

        public void RecordZoneExited(string zoneId)
        {
            Record("zone_exited", string.Empty, zoneId);
        }

        public void RecordExhibitVisited(string exhibitId, string zoneId)
        {
            Record("exhibit_visited", exhibitId, zoneId);
        }

        public void RecordNarrationPlayed(string exhibitId, string zoneId)
        {
            Record("narration_played", exhibitId, zoneId);
        }

        public void Record(string eventType, string exhibitId, string zoneId)
        {
            events.Add(new VisitEvent
            {
                eventType = eventType,
                exhibitId = exhibitId,
                zoneId = zoneId,
                timestampUtc = DateTime.UtcNow.ToString("O")
            });

            Debug.Log($"[Museum] {eventType} exhibit={exhibitId} zone={zoneId}");
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(new VisitEventCollection { items = events.ToArray() }, true);
        }

        [Serializable]
        struct VisitEventCollection
        {
            public VisitEvent[] items;
        }
    }
}
