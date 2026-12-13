using UnityEngine;

namespace PinballRoguelite
{
    public sealed class GameplayUiPrefabRegistry : MonoBehaviour
    {
        [SerializeField] private GameplayUiView _gameplayUiPrefab;
        [SerializeField] private BattleUIV2Controller _battleUiV2Prefab;

        public GameplayUiView GameplayUiPrefab => _gameplayUiPrefab;
        public GameplayUiView BattleUiPrefab => _gameplayUiPrefab;
        public BattleUIV2Controller BattleUiV2Prefab => _battleUiV2Prefab;
    }
}
