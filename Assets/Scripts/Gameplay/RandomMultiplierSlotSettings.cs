using System;
using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>Inspector-owned weights for the former ×0 settlement slot.</summary>
    [Serializable]
    public sealed class RandomMultiplierSlotSettings
    {
        [SerializeField, Min(0f)] private float multiplierOneWeight = 50f;
        [SerializeField, Min(0f)] private float multiplierTwoWeight = 35f;
        [SerializeField, Min(0f)] private float multiplierThreeWeight = 15f;

        public float RollMultiplier()
        {
            float one = Mathf.Max(0f, multiplierOneWeight);
            float two = Mathf.Max(0f, multiplierTwoWeight);
            float three = Mathf.Max(0f, multiplierThreeWeight);
            float total = one + two + three;
            if (total <= 0f) return 1f;

            float roll = UnityEngine.Random.value * total;
            if (roll < one) return 1f;
            if (roll < one + two) return 2f;
            return 3f;
        }
    }
}
