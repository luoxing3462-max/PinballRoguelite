using UnityEngine;

namespace PinballRoguelite
{
    [CreateAssetMenu(menuName = "Pinball/Home Bear Pattern")]
    public sealed class BearPatternSettings : ScriptableObject
    {
        public Texture2D texture;
        [Range(0, 1)] public float opacity = .12f;
        [Min(1)] public float iconWidth = 80f;
        [Min(16)] public float columnRepeat = 200f;
        [Min(16)] public float rowSpacing = 112f;
        public float alternateRowOffset = 100f;
        [Min(0)] public float speed = 8f;
        [Tooltip("Direction in UI coordinates. Zero points right; positive angles point down.")]
        [Range(0, 360)] public float direction = 135f;
    }
}
