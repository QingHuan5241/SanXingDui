using System;
using UnityEngine;

namespace ArchaeologyMuseum
{
    [CreateAssetMenu(fileName = "MuseumExhibit", menuName = "Archaeology Museum/Exhibit Data")]
    public sealed class MuseumExhibitData : ScriptableObject
    {
        [SerializeField] string exhibitId;
        [SerializeField] string displayName;
        [SerializeField] string period;
        [SerializeField] string craft;
        [TextArea(4, 10)]
        [SerializeField] string description;
        [SerializeField] AudioClip narration;

        public string ExhibitId => exhibitId;
        public string DisplayName => displayName;
        public string Period => period;
        public string Craft => craft;
        public string Description => description;
        public AudioClip Narration => narration;

        public void SetValues(string id, string name, string exhibitPeriod, string text, AudioClip clip = null, string exhibitCraft = "")
        {
            exhibitId = id;
            displayName = name;
            period = exhibitPeriod;
            craft = exhibitCraft;
            description = text;
            narration = clip;
        }
    }
}
