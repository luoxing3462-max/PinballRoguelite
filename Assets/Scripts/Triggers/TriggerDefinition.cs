using UnityEngine;

namespace PinballRoguelite
{
    public enum TriggerId
    {
        Explosion,
        Lightning,
        Burn,
        Lifesteal,
        Chain
    }

    [CreateAssetMenu(menuName = "Pinball Roguelite/Triggers/Trigger Definition")]
    public sealed class TriggerDefinition : ScriptableObject
    {
        [SerializeField] private TriggerId _id;
        [SerializeField] private string _displayName;
        [SerializeField] [TextArea] private string _description;
        [SerializeField] private string _temporaryIconText;
        [SerializeField] private Color _feedbackColor = Color.white;
        [SerializeField] private int _directDamage;
        [SerializeField] private int _lightningHitCount;
        [SerializeField] private int _burnStacks;
        [SerializeField] private int _healAmount;

        public TriggerId Id => _id;
        public string DisplayName => _displayName;
        public string Description => _description;
        public string TemporaryIconText => _temporaryIconText;
        public Color FeedbackColor => _feedbackColor;
        public int DirectDamage => _directDamage;
        public int LightningHitCount => _lightningHitCount;
        public int BurnStacks => _burnStacks;
        public int HealAmount => _healAmount;
    }
}
