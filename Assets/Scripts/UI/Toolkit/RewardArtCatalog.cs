using UnityEngine;

namespace PinballRoguelite
{
    [CreateAssetMenu(menuName = "Pinball Roguelite/UI/Reward Art Catalog")]
    public sealed class RewardArtCatalog : ScriptableObject
    {
        [SerializeField] private Sprite _background;
        [SerializeField] private Sprite _title;
        [SerializeField] private Sprite _confirmButton;
        [SerializeField] private Sprite _selectionCheck;
        [SerializeField] private Sprite _attackCard;
        [SerializeField] private Sprite _collisionCard;
        [SerializeField] private Sprite _generalCard;

        public Sprite Background => _background;
        public Sprite Title => _title;
        public Sprite ConfirmButton => _confirmButton;
        public Sprite SelectionCheck => _selectionCheck;

        public Sprite GetCard(RunEffectId effectId)
        {
            switch (effectId)
            {
                case RunEffectId.AttackUp:
                case RunEffectId.BlessAttack:
                case RunEffectId.CurseOverload:
                    return _attackCard;
                case RunEffectId.CollisionUp:
                case RunEffectId.BlessCollision:
                case RunEffectId.StarCollision:
                    return _collisionCard;
                default:
                    return _generalCard;
            }
        }
    }
}
