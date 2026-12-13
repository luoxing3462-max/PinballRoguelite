using UnityEngine;

namespace PinballRoguelite
{
    public sealed class RewardUiPrefabRegistry : MonoBehaviour
    {
        [SerializeField] private RewardUIController _rewardUiPrefab;

        public RewardUIController RewardUiPrefab => _rewardUiPrefab;
    }
}
