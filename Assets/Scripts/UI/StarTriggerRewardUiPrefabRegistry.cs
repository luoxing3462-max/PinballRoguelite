using UnityEngine;

namespace PinballRoguelite
{
    public sealed class StarTriggerRewardUiPrefabRegistry : MonoBehaviour
    {
        [SerializeField] private StarTriggerRewardUIController _starTriggerRewardUiPrefab;

        public StarTriggerRewardUIController StarTriggerRewardUiPrefab => _starTriggerRewardUiPrefab;
    }
}
