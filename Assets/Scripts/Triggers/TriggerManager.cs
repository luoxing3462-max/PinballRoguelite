using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public readonly struct TriggerDamageEvent
    {
        public TriggerDamageEvent(int amount, Vector2 position, Color color, TriggerId triggerId)
        {
            Amount = amount;
            Position = position;
            Color = color;
            TriggerId = triggerId;
        }

        public int Amount { get; }
        public Vector2 Position { get; }
        public Color Color { get; }
        public TriggerId TriggerId { get; }
    }

    public sealed class TriggerResolution
    {
        public readonly List<TriggerDamageEvent> DamageEvents = new List<TriggerDamageEvent>();
        public int Healing;
        public int AddedBurnStacks;
        public TriggerId SourceId;
        public Bumper2D Source;
        public Bumper2D ChainTarget;
    }

    /// <summary>
    /// Restores run-owned trigger installations onto the current board and resolves only the
    /// extra effects of an effective player collision. It never contributes to ScoreManager.
    /// </summary>
    public sealed class TriggerManager
    {
        private readonly PinballBoard _board;
        private readonly RunTriggerState _state;
        private readonly TriggerTuning _tuning;
        private readonly System.Random _random;
        private int _executionsThisLaunch;
        private int _chainExecutionsThisLaunch;
        private int _lifestealHealingThisLaunch;
        private int _burnStacks;
        private int _burnTurnsRemaining;

        public TriggerManager(PinballBoard board, RunTriggerState state, int seed)
        {
            _board = board ?? throw new ArgumentNullException(nameof(board));
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _tuning = TriggerCatalog.Tuning;
            _random = new System.Random(seed);
        }

        public bool CanInstall => _state.CanInstall(_tuning.MaximumInstalledTriggers) && GetUninstalledBumpers().Count > 0;
        public bool HasUpgradeableInstalledTrigger => _state.CanUpgrade(_tuning.MaximumTriggerLevel);
        public int InstalledCount => _state.Installed.Count;
        public int BurnStacks => _burnStacks;

        public void RestoreInstalledTriggers()
        {
            foreach (InstalledTrigger installed in _state.Installed)
            {
                Bumper2D bumper = _board.GetBumper(installed.SlotId);
                if (bumper == null)
                {
                    List<Bumper2D> candidates = GetUninstalledBumpers();
                    if (candidates.Count > 0)
                    {
                        bumper = candidates[_random.Next(candidates.Count)];
                        _state.TryRelocate(installed, bumper.SlotId);
                    }
                }
                if (bumper != null) _board.ApplyInstalledTriggerVisual(bumper, TriggerCatalog.Get(installed.TriggerId), installed.Level);
            }
        }

        public void BeginPlayerLaunch()
        {
            _executionsThisLaunch = 0;
            _chainExecutionsThisLaunch = 0;
            _lifestealHealingThisLaunch = 0;
        }

        public bool TryInstallRandom(TriggerId triggerId, out Bumper2D installedBumper)
        {
            installedBumper = null;
            if (!_state.CanInstall(_tuning.MaximumInstalledTriggers)) return false;
            List<Bumper2D> candidates = GetUninstalledBumpers();
            if (candidates.Count == 0) return false;
            installedBumper = candidates[_random.Next(candidates.Count)];
            if (!_state.TryInstall(installedBumper.SlotId, triggerId, _tuning.MaximumInstalledTriggers))
            {
                installedBumper = null;
                return false;
            }
            _board.ApplyInstalledTriggerVisual(installedBumper, TriggerCatalog.Get(triggerId), 1);
            installedBumper.PlayTriggerInstallFeedback();
            return true;
        }

        public bool TryInstallSmart(TriggerId triggerId, LaunchBehaviorStats behavior, IReadOnlyList<string> equippedMarbleIds, out Bumper2D installedBumper)
        {
            installedBumper = null;
            if (!_state.CanInstall(_tuning.MaximumInstalledTriggers)) return false;
            List<Bumper2D> candidates = GetUninstalledBumpers();
            if (candidates.Count == 0) return false;

            List<float> scores = new List<float>(candidates.Count);
            float total = 0f;
            foreach (Bumper2D candidate in candidates)
            {
                float score = ScoreInstallationSlot(candidate, triggerId, behavior, equippedMarbleIds);
                scores.Add(score);
                total += score;
            }
            float roll = (float)_random.NextDouble() * Mathf.Max(.001f, total);
            int selectedIndex = candidates.Count - 1;
            for (int index = 0; index < scores.Count; index++)
            {
                roll -= scores[index];
                if (roll > 0f) continue;
                selectedIndex = index;
                break;
            }

            installedBumper = candidates[selectedIndex];
            if (!_state.TryInstall(installedBumper.SlotId, triggerId, _tuning.MaximumInstalledTriggers))
            {
                installedBumper = null;
                return false;
            }
            _board.ApplyInstalledTriggerVisual(installedBumper, TriggerCatalog.Get(triggerId), 1);
            installedBumper.PlayTriggerInstallFeedback();
            return true;
        }

        public bool TryUpgrade(TriggerId triggerId, out InstalledTrigger upgraded)
        {
            // RunTriggerState selects the lowest-level matching instance; this manager supplies
            // the authored maximum-level boundary for all gameplay callers.
            if (!_state.TryUpgrade(triggerId, _tuning.MaximumTriggerLevel, out upgraded)) return false;
            Bumper2D upgradedBumper = FindBumper(upgraded.SlotId);
            if (upgradedBumper != null)
            {
                _board.ApplyInstalledTriggerVisual(upgradedBumper, TriggerCatalog.Get(upgraded.TriggerId), upgraded.Level);
                upgradedBumper.PlayTriggerInstallFeedback();
            }
            return true;
        }

        public bool CanUpgrade(TriggerId triggerId)
        {
            return _state.CanUpgrade(triggerId, _tuning.MaximumTriggerLevel);
        }

        public TriggerResolution Execute(Bumper2D bumper)
        {
            if (bumper == null || bumper.Trigger == null || _executionsThisLaunch >= _tuning.MaximumSpecialTriggersPerLaunch) return null;
            return ExecuteDefinition(bumper, bumper.Trigger, true);
        }

        public int ConsumeBurnAfterPlayerLaunch(out Color color)
        {
            color = Color.clear;
            if (_burnStacks <= 0 || _burnTurnsRemaining <= 0) return 0;
            int damage = _burnStacks * _tuning.BurnDamagePerStack;
            _burnTurnsRemaining--;
            if (_burnTurnsRemaining == 0) _burnStacks = 0;
            color = TriggerCatalog.Get(TriggerId.Burn).FeedbackColor;
            return damage;
        }

        private TriggerResolution ExecuteDefinition(Bumper2D source, TriggerDefinition definition, bool mayChain, float effectMultiplier = 1f)
        {
            if (_executionsThisLaunch >= _tuning.MaximumSpecialTriggersPerLaunch) return null;
            _executionsThisLaunch++;
            source.PlayTriggerHitFeedback();
            TriggerResolution resolution = new TriggerResolution { Source = source, SourceId = definition.Id };
            TriggerTuning.TriggerLevelStats stats = _tuning.GetLevelStats(definition.Id, _state.GetLevel(source.SlotId));
            int directDamage = stats != null ? stats.DirectDamage : definition.DirectDamage;
            int lightningHits = stats != null ? stats.LightningHitCount : definition.LightningHitCount;
            int burnStacks = stats != null ? stats.BurnStacks : definition.BurnStacks;
            int healAmount = stats != null ? stats.HealAmount : definition.HealAmount;

            switch (definition.Id)
            {
                case TriggerId.Explosion:
                    AddDamage(resolution, directDamage, source.transform.position, definition, effectMultiplier);
                    break;
                case TriggerId.Lightning:
                    for (int index = 0; index < lightningHits; index++)
                        AddDamage(resolution, directDamage, source.transform.position, definition, effectMultiplier);
                    break;
                case TriggerId.Burn:
                    int addedStacks = Mathf.Clamp(Mathf.RoundToInt(burnStacks * effectMultiplier), 0, _tuning.MaximumBurnStacks - _burnStacks);
                    _burnStacks += addedStacks;
                    if (addedStacks > 0) _burnTurnsRemaining = _tuning.BurnDurationEnemyTurns;
                    resolution.AddedBurnStacks = addedStacks;
                    break;
                case TriggerId.Lifesteal:
                    AddDamage(resolution, directDamage, source.transform.position, definition, effectMultiplier);
                    int healing = Mathf.Min(Mathf.RoundToInt(healAmount * effectMultiplier), _tuning.MaximumLifestealHealingPerLaunch - _lifestealHealingThisLaunch);
                    if (healing > 0)
                    {
                        _lifestealHealingThisLaunch += healing;
                        resolution.Healing = healing;
                    }
                    break;
                case TriggerId.Chain:
                    ResolveChain(source, resolution, mayChain);
                    break;
            }
            return resolution;
        }

        private void ResolveChain(Bumper2D source, TriggerResolution resolution, bool mayChain)
        {
            if (!mayChain || _chainExecutionsThisLaunch >= _tuning.MaximumChainExecutionsPerLaunch)
            {
                AddDamage(resolution, _tuning.ChainFallbackDamage, source.transform.position, TriggerCatalog.Get(TriggerId.Chain));
                return;
            }

            List<Bumper2D> candidates = new List<Bumper2D>();
            foreach (Bumper2D bumper in _board.Bumpers)
            {
                if (bumper == null || bumper == source || bumper.Trigger == null || bumper.Trigger.Id == TriggerId.Chain) continue;
                candidates.Add(bumper);
            }
            if (candidates.Count == 0)
            {
                AddDamage(resolution, _tuning.ChainFallbackDamage, source.transform.position, TriggerCatalog.Get(TriggerId.Chain));
                return;
            }

            _chainExecutionsThisLaunch++;
            Bumper2D target = candidates[_random.Next(candidates.Count)];
            resolution.ChainTarget = target;
            int sourceLevel = _state.GetLevel(source.SlotId);
            TriggerTuning.TriggerLevelStats sourceStats = _tuning.GetLevelStats(TriggerId.Chain, sourceLevel);
            float multiplier = sourceStats != null ? sourceStats.ChainMultiplier : 1f;
            TriggerResolution chained = ExecuteDefinition(target, target.Trigger, false, multiplier);
            if (chained == null) return;
            resolution.DamageEvents.AddRange(chained.DamageEvents);
            resolution.Healing += chained.Healing;
            resolution.AddedBurnStacks += chained.AddedBurnStacks;
        }

        private List<Bumper2D> GetUninstalledBumpers()
        {
            List<Bumper2D> candidates = new List<Bumper2D>();
            foreach (Bumper2D bumper in _board.Bumpers)
                if (bumper != null && bumper.Trigger == null && !_state.ContainsSlot(bumper.SlotId))
                    candidates.Add(bumper);
            return candidates;
        }

        private Bumper2D FindBumper(string slotId)
        {
            foreach (Bumper2D bumper in _board.Bumpers)
                if (bumper != null && bumper.SlotId == slotId)
                    return bumper;
            return null;
        }

        private float ScoreInstallationSlot(Bumper2D candidate, TriggerId triggerId, LaunchBehaviorStats behavior, IReadOnlyList<string> equippedMarbleIds)
        {
            float baselineHeat = EstimateBaselineHeat(candidate);
            float globalHeat = behavior != null ? behavior.GetSlotHeat(candidate.SlotId, baselineHeat) : baselineHeat;
            float habitHeat = behavior != null ? behavior.GetEquippedSlotHeat(candidate.SlotId, equippedMarbleIds, baselineHeat) : baselineHeat;
            float affinity = GetEquippedAffinity(triggerId, equippedMarbleIds, behavior);
            float spread = GetSpreadScore(candidate);
            float random = (float)_random.NextDouble();
            return Mathf.Max(.01f, globalHeat * _tuning.HeatWeight + habitHeat * _tuning.HabitWeight + affinity * _tuning.MarbleFitWeight + spread * _tuning.SpreadWeight + random * _tuning.RandomWeight);
        }

        private float GetEquippedAffinity(TriggerId triggerId, IReadOnlyList<string> equippedMarbleIds, LaunchBehaviorStats behavior)
        {
            if (equippedMarbleIds == null || equippedMarbleIds.Count == 0) return 1f;
            float total = 0f;
            foreach (string marbleId in equippedMarbleIds)
            {
                float usage = behavior != null ? behavior.GetMarbleUsage(marbleId) : 0f;
                total += _tuning.GetMarbleAffinity(marbleId, triggerId) * Mathf.Max(.25f, usage);
            }
            return total / equippedMarbleIds.Count;
        }

        private float EstimateBaselineHeat(Bumper2D bumper)
        {
            Bounds bounds = _board.PlayfieldBounds;
            float centrality = 1f - Mathf.Clamp01(Mathf.Abs(bumper.transform.position.x - bounds.center.x) / Mathf.Max(.01f, bounds.extents.x));
            float height = Mathf.InverseLerp(bounds.min.y, bounds.max.y, bumper.transform.position.y);
            return 1f + centrality * .45f + height * .20f;
        }

        private float GetSpreadScore(Bumper2D candidate)
        {
            float minimumDistance = float.MaxValue;
            foreach (InstalledTrigger installed in _state.Installed)
            {
                Bumper2D other = _board.GetBumper(installed.SlotId);
                if (other == null) continue;
                minimumDistance = Mathf.Min(minimumDistance, Vector2.Distance(candidate.transform.position, other.transform.position));
            }
            if (minimumDistance == float.MaxValue) return 1f;
            return Mathf.Clamp01(minimumDistance / Mathf.Max(.01f, _board.PlayfieldBounds.size.x * .35f));
        }

        private static void AddDamage(TriggerResolution resolution, int amount, Vector2 position, TriggerDefinition definition, float multiplier = 1f)
        {
            int resolvedAmount = Mathf.RoundToInt(amount * Mathf.Max(0f, multiplier));
            if (resolvedAmount <= 0) return;
            resolution.DamageEvents.Add(new TriggerDamageEvent(resolvedAmount, position, definition.FeedbackColor, definition.Id));
        }
    }
}
