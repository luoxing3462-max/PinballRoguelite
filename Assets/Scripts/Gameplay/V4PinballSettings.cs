using System;
using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>
    /// Inspector-owned tuning for the V4 full-board combat loop.  The runtime never keeps a
    /// second hidden copy of these values, which keeps balancing changes safe to make in Unity.
    /// </summary>
    [Serializable]
    public sealed class V4EncounterSettings
    {
        [Tooltip("Ordinary monster counts by local battle level. The Boss encounter uses its own count.")]
        public int[] normalCountsByLevel = { 2, 2, 3, 3, 4 };
        [Min(0)] public int bossCompanions = 2;
        [Min(1f)] public float bossScale = 4f;
        [Min(1f)] public float baseHealth = 8f;
        [Min(0f)] public float healthPerLevel = 2.5f;
        [Min(0f)] public float healthPerLevelSquared = .8f;
        [Min(.01f)] public float impHealthMultiplier = 1f;
        [Min(.01f)] public float slimeHealthMultiplier = 1.2f;
        [Min(.01f)] public float ghostHealthMultiplier = .9f;
        [Min(.01f)] public float bossHealthMultiplier = 4.5f;
        [Tooltip("Health multipliers by territory, starting at territory 1. Later territories reuse the final configured value.")]
        public float[] territoryHealthMultipliers = { 1f };

        public int GetMonsterCount(int localLevel, bool bossLevel)
        {
            if (bossLevel) return 1 + Mathf.Max(0, bossCompanions);
            return normalCountsByLevel == null || normalCountsByLevel.Length == 0
                ? 2 : Mathf.Max(1, normalCountsByLevel[Mathf.Clamp(localLevel - 1, 0, normalCountsByLevel.Length - 1)]);
        }

        public int GetBaseHealth(int localLevel)
        {
            int level = Mathf.Max(1, localLevel);
            return Mathf.FloorToInt(baseHealth + healthPerLevel * level + healthPerLevelSquared * level * level + .5f);
        }

        public int GetHealth(int localLevel, int territory, int appearance, bool boss)
        {
            float creature = boss ? bossHealthMultiplier : appearance == 1 ? slimeHealthMultiplier
                : appearance == 2 ? ghostHealthMultiplier : impHealthMultiplier;
            float region = territoryHealthMultipliers == null || territoryHealthMultipliers.Length == 0 ? 1f
                : territoryHealthMultipliers[Mathf.Clamp(territory - 1, 0, territoryHealthMultipliers.Length - 1)];
            return Mathf.Max(1, Mathf.FloorToInt(GetBaseHealth(localLevel) * creature * region + .5f));
        }
    }

    [Serializable]
    public sealed class V4LayoutSettings
    {
        public bool useMeasuredMonsterSlots = true;
        public bool placeRouteSpecials = true;
        public bool bounceAssist;
        [Range(0f, 8f)] public float maximumAssistDegrees = 5f;
        [Range(0f, 25f)] public float assistSearchAngle = 15f;
        [Min(.1f)] public float assistRadius = 2.3f;
        [Min(.05f)] public float assistCooldown = .24f;
        public bool debugMonsterSlots;
        public bool debugSpecialRoutes;
        public bool debugHeatmap;
        public bool debugBounceAssist;
    }

    [Serializable]
    public sealed class V4VortexRecoverySettings
    {
        [Range(0, 2)] public int maximumReturnsPerMarble = 2;
        [Min(.01f)] public float sinkSeconds = .15f;
        [Min(0f)] public float hiddenSeconds = .12f;
        [Min(.1f)] public float dropSpeed = 3f;
        [Min(0f)] public float clearance = .05f;
        [Range(0, 40)] public int randomDropAttempts = 16;
        [Tooltip("Horizontal range in 750 x 1334 design coordinates.")]
        public Vector2 dropZoneX = new Vector2(100f, 590f);
        [Range(110f, 165f)] public float dropZoneY = 145f;
        [Range(80f, 610f)] public float fallbackX = 346.5f;
    }

    [Serializable]
    public sealed class V4PinballSettings
    {
        public const int DefaultStartingAmmo = 6;

        [Header("Board Layout")]
        [Tooltip("Keep the reference peg layout. The run still spawns enemies and installs the selected core.")]
        public bool normalPegsOnly = true;

        private static readonly Vector2 RightMiddleCorePosition = new Vector2(608f, 600f);
        private static readonly Vector2 RightUpperCorePosition = new Vector2(610f, 250f);

        // Migrate both former launch-lane slots in serialized settings and run checkpoints.
        internal static Vector2 ResolveCorePosition(Vector2 position)
        {
            if (position == new Vector2(145f, 148f)) return RightMiddleCorePosition;
            if (position == new Vector2(485f, 148f)) return RightUpperCorePosition;
            return position;
        }

        [Tooltip("Five reserved V4 core-peg centers in 750 × 1334 design pixels, in SpecialPegSlot order.")]
        public Vector2[] corePegSlots =
        {
            RightMiddleCorePosition, RightUpperCorePosition, new Vector2(72f, 300f),
            new Vector2(608f, 442f), new Vector2(72f, 600f)
        };

        [Header("Bounce")]
        [Range(0f, 1f)] public float bouncinessMultiplier = .5f;

        [Header("Ammo")]
        [Min(1)] public int startingAmmo = DefaultStartingAmmo;
        [Range(0, 100), Tooltip("Chance (%) to restore one ammo per marble that finishes sinking into the bottom exit.")]
        public int drainAmmoReturnPercent = 10;
        [Tooltip("Maximum active marbles, including slots reserved for split children.")]
        [Min(1)] public int maximumActiveMarbles = 40;

        [Header("Hold for rapid fire")]
        [Min(.05f)] public float rapidHoldSeconds = .22f;
        [Min(.24f)] public float rapidIntervalSeconds = .48f;

        [Header("V4 charge launch")]
        [Tooltip("Upward launch speed in world units per second by charge fraction.")]
        public AnimationCurve chargeToLaunchSpeed = AnimationCurve.Linear(0f, 12f, 1f, 35f);
        [Tooltip("Horizontal aim at the first row, as a fraction of playfield width measured from the left. Converted to exit speed using flight time.")]
        public AnimationCurve chargeToEntryX = new AnimationCurve(
            new Keyframe(0f, .87f), new Keyframe(.25f, .77f), new Keyframe(.5f, .51f),
            new Keyframe(.75f, .26f), new Keyframe(1f, .13f));
        [Tooltip("Vertical exit velocity in world units per second. Negative points down.")]
        public AnimationCurve chargeToExitVerticalSpeed = AnimationCurve.Linear(0f, -2f, 1f, 0f);
        public bool debugChargeTrajectory;

        [Header("V4 encounter")]
        public V4EncounterSettings encounter = new V4EncounterSettings();
        public V4LayoutSettings layout = new V4LayoutSettings();

        [Header("Element peg damage")]
        [Min(0)] public int explosionDamage = 8;
        [Tooltip("Radius of the explosion animation in world units. Damage applies to all living monsters.")]
        [Min(.1f)] public float explosionRadius = 1.5f;
        [Min(0)] public int lightningDamage = 6;
        [Min(0)] public int lightningChainTargets = 2;
        [Tooltip("Maximum distance per chain jump. Zero allows any remaining target.")]
        [Min(0f)] public float lightningChainRadius;
        [Min(0)] public int burnInitialDamage = 3;
        [Min(1)] public int burnDamagePerTick = 2;
        [Min(.1f)] public float burnTickSeconds = 1f;
        [Tooltip("Duration is this many ticks multiplied by the tick interval.")]
        [Min(1)] public int burnTicks = 3;

        [Header("Cards")]
        [Min(1)] public int cardChargeRequired = 6;
        [Min(0), Tooltip("Quarter-point units per valid green peg contact (4 = 1 point).")]
        public int greenPegChargeUnits = 4;
        [Min(0), Tooltip("Quarter-point units per completed shot with a bottom drain (1 = 0.25 points).")]
        public int landingChargeUnits = 1;
        [Range(.05f, 1f)] public float inactiveCardOpacity = .3f;
        [Min(1)] public int ammunitionCardAmount = 3;
        [Min(1)] public int coinCardBonus = 1;

        [Header("Split")]
        [Tooltip("Generation zero is the launched marble. Marbles at this generation or higher cannot split.")]
        [Min(0)] public int maximumSplitGeneration = 4;
        [Range(0f, 1f)] public float splitX2Chance = .50f;
        [Range(0f, 1f)] public float splitX3Chance = .30f;
        [Range(0f, 1f)] public float splitX4Chance = .15f;
        [Range(0f, 1f)] public float splitX5Chance = .05f;
        [Range(1f, 30f)] public float splitChildImpulse = 5.5f;
        [Tooltip("Reference grid slot IDs for the left, center and right permanent x2 points.")]
        public int[] fixedSplitSlots = { 7, 9, 11 };
        [Tooltip("Random split point count, inclusive.")]
        public Vector2Int roundSplitCount = new Vector2Int(2, 4);
        [Tooltip("Random split region in 750 x 1334 design coordinates.")]
        public Rect roundSplitRegion = new Rect(120f, 520f, 450f, 322f);

        [Header("Recycle Drop Zone")]
        public V4VortexRecoverySettings vortexRecovery = new V4VortexRecoverySettings();

        [Header("Marble safety recovery")]
        [Tooltip("Last-resort retirement time for a V4 marble that misses the exit trigger.")]
        [Min(1f)] public float marbleSafetyLifetime = 15.5f;
        [Tooltip("World-space margin outside the board before an escaped marble is retired.")]
        [Min(.1f)] public float marbleOutOfBoundsPadding = 1f;

        public int RollSplitTotal(System.Random random, float highWeight = 1f)
        {
            float x2 = Mathf.Max(0f, splitX2Chance);
            highWeight = Mathf.Max(0f, highWeight);
            float x3 = Mathf.Max(0f, splitX3Chance) * highWeight;
            float x4 = Mathf.Max(0f, splitX4Chance) * highWeight;
            float x5 = Mathf.Max(0f, splitX5Chance) * highWeight;
            float total = x2 + x3 + x4 + x5;
            if (total <= 0f) return 2;
            double roll = random.NextDouble() * total;
            if (roll < x2) return 2;
            if (roll < x2 + x3) return 3;
            if (roll < x2 + x3 + x4) return 4;
            return 5;
        }
    }
}
