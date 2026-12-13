using UnityEngine;

namespace PinballRoguelite
{
    public sealed class CoreSelectionUiPrefabRegistry : MonoBehaviour
    {
        [SerializeField] private CoreSelectionUIController _coreSelectionUiPrefab;

        public CoreSelectionUIController CoreSelectionUiPrefab => _coreSelectionUiPrefab;
    }
}
