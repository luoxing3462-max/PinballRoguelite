using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    [CreateAssetMenu(menuName = "Pinball Roguelite/Triggers/Trigger Tuning")]
    public sealed class TriggerTuning : ScriptableObject
    {
        [Serializable]
        public sealed class TriggerLevelStats
        {
            [SerializeField] private TriggerId _triggerId;
            [SerializeField] [Range(1, 3)] private int _level = 1;
            [SerializeField] private int _directDamage;
            [SerializeField] private int _lightningHitCount;
            [SerializeField] private int _burnStacks;
            [SerializeField] private int _healAmount;
            [SerializeField] private float _chainMultiplier = 1f;

            public TriggerId TriggerId => _triggerId;
            public int Level => _level;
            public int DirectDamage => _directDamage;
            public int LightningHitCount => _lightningHitCount;
            public int BurnStacks => _burnStacks;
            public int HealAmount => _healAmount;
            public float ChainMultiplier => _chainMultiplier;
        }

        [Serializable]
        public sealed class MarbleAffinity
        {
            [SerializeField] private string _marbleId;
            [SerializeField] private TriggerId[] _primaryTriggers = Array.Empty<TriggerId>();
            [SerializeField] private TriggerId[] _secondaryTriggers = Array.Empty<TriggerId>();

            public string MarbleId => _marbleId;

            public float GetWeight(TriggerId triggerId)
            {
                foreach (TriggerId primary in _primaryTriggers)
                    if (primary == triggerId)
                        return 2f;
                foreach (TriggerId secondary in _secondaryTriggers)
                    if (secondary == triggerId)
                        return 1.25f;
                return 1f;
            }
        }

        [SerializeField] private int _maximumInstalledTriggers = 6;
        [SerializeField] [Range(1, 3)] private int _maximumTriggerLevel = 3;
        [SerializeField] private int _maximumSpecialTriggersPerLaunch = 10;
        [SerializeField] private int _maximumChainExecutionsPerLaunch = 3;
        [SerializeField] private int _maximumLifestealHealingPerLaunch = 6;
        [SerializeField] private int _maximumBurnStacks = 10;
        [SerializeField] private int _burnDamagePerStack = 1;
        [SerializeField] private int _burnDurationEnemyTurns = 3;
        [SerializeField] private int _chainFallbackDamage = 2;
        [SerializeField] private int _fullBoardStarCoinReward = 12;
        [SerializeField] [Range(0f, 1f)] private float _heatWeight = .35f;
        [SerializeField] [Range(0f, 1f)] private float _habitWeight = .25f;
        [SerializeField] [Range(0f, 1f)] private float _marbleFitWeight = .20f;
        [SerializeField] [Range(0f, 1f)] private float _spreadWeight = .10f;
        [SerializeField] [Range(0f, 1f)] private float _randomWeight = .10f;
        [SerializeField] private List<TriggerLevelStats> _levelStats = new List<TriggerLevelStats>();
        [SerializeField] private List<MarbleAffinity> _marbleAffinities = new List<MarbleAffinity>();

        public int MaximumInstalledTriggers => _maximumInstalledTriggers;
        public int MaximumTriggerLevel => _maximumTriggerLevel;
        public int MaximumSpecialTriggersPerLaunch => _maximumSpecialTriggersPerLaunch;
        public int MaximumChainExecutionsPerLaunch => _maximumChainExecutionsPerLaunch;
        public int MaximumLifestealHealingPerLaunch => _maximumLifestealHealingPerLaunch;
        public int MaximumBurnStacks => _maximumBurnStacks;
        public int BurnDamagePerStack => _burnDamagePerStack;
        public int BurnDurationEnemyTurns => _burnDurationEnemyTurns;
        public int ChainFallbackDamage => _chainFallbackDamage;
        public int FullBoardStarCoinReward => _fullBoardStarCoinReward;
        public float HeatWeight => _heatWeight;
        public float HabitWeight => _habitWeight;
        public float MarbleFitWeight => _marbleFitWeight;
        public float SpreadWeight => _spreadWeight;
        public float RandomWeight => _randomWeight;

        public TriggerLevelStats GetLevelStats(TriggerId triggerId, int level)
        {
            foreach (TriggerLevelStats stats in _levelStats)
                if (stats != null && stats.TriggerId == triggerId && stats.Level == Mathf.Clamp(level, 1, _maximumTriggerLevel))
                    return stats;
            return null;
        }

        public float GetMarbleAffinity(string marbleId, TriggerId triggerId)
        {
            foreach (MarbleAffinity affinity in _marbleAffinities)
                if (affinity != null && affinity.MarbleId == marbleId)
                    return affinity.GetWeight(triggerId);
            return 1f;
        }
    }
}
