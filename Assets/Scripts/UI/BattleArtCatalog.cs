using UnityEngine;

namespace PinballRoguelite
{
    [CreateAssetMenu(fileName = "BattleArtCatalog", menuName = "Pinball Roguelite/UI/Battle Art Catalog")]
    public sealed class BattleArtCatalog : ScriptableObject
    {
        [Header("Backgrounds")]
        [SerializeField] private Sprite battleBackground;
        [SerializeField] private Sprite battleGround;
        [SerializeField] private Sprite bottomBackground;
        [SerializeField] private Sprite boardTexture;
        [SerializeField] private Sprite boardFrame;

        [Header("Characters")]
        [SerializeField] private Sprite playerCharacter;
        [SerializeField] private Sprite playerWeapon;
        [SerializeField] private Sprite enemyCharacter;

        [Header("Defense Volley")]
        [SerializeField] private Sprite defenseVolleyProjectile;

        [Header("HUD")]
        [SerializeField] private Sprite playerInfoBack;
        [SerializeField] private Sprite playerAvatar;
        [SerializeField] private Sprite playerHealthBack;
        [SerializeField] private Sprite playerHealthFill;
        [SerializeField] private Sprite enemyInfoBack;
        [SerializeField] private Sprite enemyAvatar;
        [SerializeField] private Sprite enemyHealthBack;
        [SerializeField] private Sprite enemyHealthFill;
        [SerializeField] private Sprite damageBack;
        [SerializeField] private Sprite damageTitle;

        [Header("Enemy Attack Countdown")]
        [SerializeField] private Sprite enemyAttackIcon;
        [SerializeField] private Sprite attackCountdownBackground;
        [SerializeField] private Sprite attackCountdownTrack;
        [SerializeField] private Sprite currentStepIndicator;
        [SerializeField] private Sprite attackStepNode;

        [Header("Board")]
        [SerializeField] private Sprite normalPeg;
        [SerializeField] private Sprite explosionPeg;
        [SerializeField] private Sprite lightningPeg;
        [SerializeField] private Sprite burnPeg;
        [SerializeField] private Sprite lifestealPeg;
        [SerializeField] private Sprite slopePegLeft;
        [SerializeField] private Sprite slopePegRight;
        [SerializeField] private Sprite slotDivider;
        [SerializeField] private Sprite starSlot;
        [SerializeField] private Sprite slotX0;
        [SerializeField] private Sprite slotX1;
        [SerializeField] private Sprite slotX2;
        [SerializeField] private Sprite slotX3;
        [SerializeField] private Sprite launcherSpring;
        [SerializeField] private Sprite launcherSpringCap;
        [SerializeField] private Sprite launcherLoadedMarble;

        [Header("Controls")]
        [SerializeField] private Sprite normalButton;
        [SerializeField] private Sprite normalButtonPressed;
        [SerializeField] private Sprite normalButtonIcon;
        [SerializeField] private Sprite splitButton;
        [SerializeField] private Sprite splitButtonPressed;
        [SerializeField] private Sprite splitButtonIcon;
        [SerializeField] private Sprite launchButton;
        [SerializeField] private Sprite launchButtonPressed;
        [SerializeField] private Sprite launchButtonIcon;
        [SerializeField] private Sprite launchButtonDecoration;

        [Header("V3 Bottom Controls")]
        [SerializeField] private Sprite battleBottomPanelBackground;
        [SerializeField] private Sprite currentMarbleDisplayBackground;
        [SerializeField] private Sprite launchButtonBackground;
        [SerializeField] private Sprite launchButtonPressedBackground;
        [SerializeField] private Sprite switchMarbleButtonBackground;
        [SerializeField] private Sprite switchMarbleButtonIcon;

        [Header("Marble Icons")]
        [SerializeField] private Sprite normalMarbleIcon;
        [SerializeField] private Sprite splitMarbleIcon;
        [SerializeField] private Sprite gravityMarbleIcon;
        [SerializeField] private Sprite pierceMarbleIcon;
        [SerializeField] private Sprite bounceMarbleIcon;
        [SerializeField] private Sprite luckyMarbleIcon;

        public Sprite BattleBackground => battleBackground;
        public Sprite BattleGround => battleGround;
        public Sprite BottomBackground => bottomBackground;
        public Sprite BoardTexture => boardTexture;
        public Sprite BoardFrame => boardFrame;
        public Sprite PlayerCharacter => playerCharacter;
        public Sprite PlayerWeapon => playerWeapon;
        public Sprite EnemyCharacter => enemyCharacter;
        public Sprite DefenseVolleyProjectile => defenseVolleyProjectile;
        public Sprite PlayerInfoBack => playerInfoBack;
        public Sprite PlayerAvatar => playerAvatar;
        public Sprite PlayerHealthBack => playerHealthBack;
        public Sprite PlayerHealthFill => playerHealthFill;
        public Sprite EnemyInfoBack => enemyInfoBack;
        public Sprite EnemyAvatar => enemyAvatar;
        public Sprite EnemyHealthBack => enemyHealthBack;
        public Sprite EnemyHealthFill => enemyHealthFill;
        public Sprite DamageBack => damageBack;
        public Sprite DamageTitle => damageTitle;
        public Sprite EnemyAttackIcon => enemyAttackIcon;
        public Sprite AttackCountdownBackground => attackCountdownBackground;
        public Sprite AttackCountdownTrack => attackCountdownTrack;
        public Sprite CurrentStepIndicator => currentStepIndicator;
        public Sprite AttackStepNode => attackStepNode;
        public Sprite NormalPeg => normalPeg;
        public Sprite ExplosionPeg => explosionPeg;
        public Sprite LightningPeg => lightningPeg;
        public Sprite BurnPeg => burnPeg;
        public Sprite LifestealPeg => lifestealPeg;
        public Sprite SlopePegLeft => slopePegLeft;
        public Sprite SlopePegRight => slopePegRight;
        public Sprite SlotDivider => slotDivider;
        public Sprite StarSlot => starSlot;
        public Sprite SlotX0 => slotX0;
        public Sprite SlotX1 => slotX1;
        public Sprite SlotX2 => slotX2;
        public Sprite SlotX3 => slotX3;
        public Sprite LauncherSpring => launcherSpring;
        public Sprite LauncherSpringCap => launcherSpringCap;
        public Sprite LauncherLoadedMarble => launcherLoadedMarble;
        public Sprite NormalButton => normalButton;
        public Sprite NormalButtonPressed => normalButtonPressed;
        public Sprite NormalButtonIcon => normalButtonIcon;
        public Sprite SplitButton => splitButton;
        public Sprite SplitButtonPressed => splitButtonPressed;
        public Sprite SplitButtonIcon => splitButtonIcon;
        public Sprite LaunchButton => launchButton;
        public Sprite LaunchButtonPressed => launchButtonPressed;
        public Sprite LaunchButtonIcon => launchButtonIcon;
        public Sprite LaunchButtonDecoration => launchButtonDecoration;
        public Sprite BattleBottomPanelBackground => battleBottomPanelBackground;
        public Sprite CurrentMarbleDisplayBackground => currentMarbleDisplayBackground;
        public Sprite LaunchButtonBackground => launchButtonBackground;
        public Sprite LaunchButtonPressedBackground => launchButtonPressedBackground;
        public Sprite SwitchMarbleButtonBackground => switchMarbleButtonBackground;
        public Sprite SwitchMarbleButtonIcon => switchMarbleButtonIcon;

        public Sprite GetTriggerPeg(TriggerId triggerId)
        {
            switch (triggerId)
            {
                case TriggerId.Explosion: return explosionPeg;
                case TriggerId.Lightning: return lightningPeg;
                case TriggerId.Burn: return burnPeg;
                case TriggerId.Lifesteal: return lifestealPeg;
                default: return null;
            }
        }

        public Sprite GetMarbleIcon(string marbleId)
        {
            switch (marbleId)
            {
                case MarbleCatalog.Split: return splitMarbleIcon;
                case MarbleCatalog.Gravity: return gravityMarbleIcon;
                case MarbleCatalog.Pierce: return pierceMarbleIcon;
                case MarbleCatalog.Bounce: return bounceMarbleIcon;
                case MarbleCatalog.Lucky: return luckyMarbleIcon;
                default: return normalMarbleIcon;
            }
        }
    }
}
