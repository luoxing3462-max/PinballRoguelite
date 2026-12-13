using UnityEngine;

namespace PinballRoguelite
{
    [CreateAssetMenu(menuName = "Pinball Roguelite/UI/Core Selection Art Catalog")]
    public sealed class CoreSelectionArtCatalog : ScriptableObject
    {
        [SerializeField] private Sprite _background;
        [SerializeField] private Sprite _header;
        [SerializeField] private Sprite _selectionCheck;
        [SerializeField] private Sprite _confirmButton;
        [SerializeField] private Sprite _explosionCard;
        [SerializeField] private Sprite _explosionRibbon;
        [SerializeField] private Sprite _lightningCard;
        [SerializeField] private Sprite _lightningRibbon;
        [SerializeField] private Sprite _burnCard;
        [SerializeField] private Sprite _burnRibbon;
        [SerializeField] private Sprite _lifestealCard;
        [SerializeField] private Sprite _lifestealRibbon;

        public Sprite Background => _background;
        public Sprite Header => _header;
        public Sprite SelectionCheck => _selectionCheck;
        public Sprite ConfirmButton => _confirmButton;

        public Sprite GetCard(TriggerId triggerId)
        {
            switch (triggerId)
            {
                case TriggerId.Explosion: return _explosionCard;
                case TriggerId.Lightning: return _lightningCard;
                case TriggerId.Burn: return _burnCard;
                case TriggerId.Lifesteal: return _lifestealCard;
                default: return null;
            }
        }

        public Sprite GetRibbon(TriggerId triggerId)
        {
            switch (triggerId)
            {
                case TriggerId.Explosion: return _explosionRibbon;
                case TriggerId.Lightning: return _lightningRibbon;
                case TriggerId.Burn: return _burnRibbon;
                case TriggerId.Lifesteal: return _lifestealRibbon;
                default: return null;
            }
        }
    }
}
