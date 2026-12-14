using System;
using System.Collections.Generic;

namespace PinballRoguelite
{
    [Serializable]
    internal struct V4CoreInstallation
    {
        public int slot;
        public V4PegKind kind;
        public UnityEngine.Vector2 designPosition;
    }

    [Serializable]
    internal sealed class V4RunCheckpoint
    {
        public string territory;
        public bool continuous, awaitingConfirmation, startedBattle;
        public int level;
        public bool pendingCoreReward;
        public bool pendingBossResult;
        public long cardChargePoints; // Legacy saves stored whole points.
        public long cardChargeUnits;
        public long cardChargeThresholdUnits;
        public int cardRewardsClaimed;
        public int ammo = -1;
        public int coins;
        public List<V4CoreInstallation> cores;
        public List<V4RunCardRank> cards;
        public bool extraChoice;
        public V4BattleGold battleGold;
        public List<int> goldKillClaims;
        public bool goldPegClaimed;
        public bool coreRerolled, pendingPreparation, preparationUsed;
        public int battleSeed, rerolledAtLevel;
        public string storeBattleId;
    }

    [Serializable]
    internal struct V4RunCardRank
    {
        public string id;
        public int rank;
    }

    public sealed class RunState
    {
        public RunEffects Effects { get; } = new RunEffects();
        public RunTriggerState Triggers { get; } = new RunTriggerState();
        public LaunchBehaviorStats Behavior { get; } = new LaunchBehaviorStats();
        public BattleProgression Progression { get; private set; }
        public BattleLevel ActiveLevel { get; private set; }
        public int CompletedLevels { get; private set; }
        private readonly List<V4CoreInstallation> v4CoreInstallations = new List<V4CoreInstallation>(5);
        internal IReadOnlyList<V4CoreInstallation> V4CoreInstallations => v4CoreInstallations;
        internal bool V4CoreRewardPending { get; private set; }
        internal bool V4BossResultPending { get; private set; }
        internal V4BattleGold BattleGold { get; private set; }
        private List<int> goldKillClaims = new List<int>();
        private bool goldPegClaimed;
        internal bool CoreRerolled { get; private set; }
        internal int RerolledAtLevel { get; private set; }
        internal bool PreparationPending { get; private set; }
        internal bool PreparationUsed { get; private set; }
        internal int BattleSeed { get; private set; }
        internal string StoreBattleId { get; private set; }
        public V4PegKind? V4OpeningCore => v4CoreInstallations.Count > 0 ? v4CoreInstallations[0].kind : (V4PegKind?)null;
        public V4RunCards V4Cards { get; } = new V4RunCards();
        private readonly List<string> equippedMarbleIds = new List<string>();
        public IReadOnlyList<string> EquippedMarbleIds => equippedMarbleIds.Count == 2 ? equippedMarbleIds : DefaultMarbles;
        private static readonly IReadOnlyList<string> DefaultMarbles = new[] { MarbleCatalog.Normal, MarbleCatalog.Normal };

        public void StartNewRun() => StartNewRun(BattleProgression.Load());

        internal void StartNewRun(BattleProgression chapter) => ResetBattle(chapter, chapter.LevelAt(1));

        private void ResetBattle(BattleProgression chapter, BattleLevel level)
        {
            Progression = chapter;
            CompletedLevels = 0;
            ActiveLevel = level;
            v4CoreInstallations.Clear();
            V4CoreRewardPending = false;
            V4BossResultPending = AwaitingConfirmation = false;
            V4Cards.Reset();
            CoreRerolled = PreparationPending = PreparationUsed = false;
            RerolledAtLevel = 0;
            startedBattle = false;
            BattleSeed = Guid.NewGuid().GetHashCode();
            StoreBattleId = Guid.NewGuid().ToString("N");
            ResetBattleGold();
            Effects.Reset();
            Triggers.Reset();
            Behavior.Reset();
            equippedMarbleIds.Clear();
            equippedMarbleIds.Add(MarbleCatalog.Normal);
            equippedMarbleIds.Add(MarbleCatalog.Normal);
        }

        internal bool AwaitingConfirmation { get; private set; }
        private bool startedBattle;
        internal void MarkShotStarted() => startedBattle = true;

        // Discard the shot and build, but keep the receipt ledger for this level.
        // A later retry must not pay the same enemy or coin pickup twice.
        internal bool ResetLevelCheckpoint(BattleLevel level, V4CardCollection wallet)
        {
            if (wallet == null || level?.Continuous != true || wallet.HighestUnlockedLevel != level.LevelId ||
                !CanPayBattle(level, wallet)) return false;
            return wallet.SetRunCheckpoint(new V4RunCheckpoint
            {
                continuous = true, territory = Progression.territoryId, level = level.LevelId,
                battleSeed = BattleSeed, storeBattleId = Guid.NewGuid().ToString("N"),
                goldKillClaims = new List<int>(goldKillClaims), goldPegClaimed = goldPegClaimed,
                battleGold = BattleGold, coins = Effects.Coins
            });
        }

        internal bool StartCurrentLevel(V4CardCollection wallet)
        {
            var level = BattleProgression.ForLevel(wallet.HighestUnlockedLevel);
            ResetBattle(level.Theme, level);
            var saved = wallet.RunCheckpoint;
            if (saved != null && saved.continuous && saved.level == level.LevelId)
            {
                // Restart an interrupted attempt on its original board. Never repay its kills.
                StoreBattleId = saved.storeBattleId;
                BattleSeed = saved.battleSeed;
                BattleGold = saved.battleGold;
                goldKillClaims = new List<int>(saved.goldKillClaims ?? new List<int>());
                goldPegClaimed = saved.goldPegClaimed;
                Effects.AddCoins(saved.coins);
                AwaitingConfirmation = saved.awaitingConfirmation;
                startedBattle = saved.startedBattle;
                if (saved.ammo >= 0) Effects.SetV4Ammo(saved.ammo);
                RestoreCards(saved, wallet.Catalog);
                return true;
            }
            if (wallet.SetRunCheckpoint(Snapshot(level.LevelId, false))) return true;
            EndRun();
            return false;
        }

        internal bool PrepareLevelVictory(BattleLevel level, V4CardCollection wallet)
        {
            if (!level.Continuous || !CanPayBattle(level, wallet)) return false;
            var pending = Snapshot(level.LevelId, false);
            pending.awaitingConfirmation = true;
            int reward = Progression.goldRewards.ForResult(level.RewardTier, true);
            int bounty = level.IsBossBattle ? wallet.GrowthBonus("SKILL_07") :
                level.Type == BattleLevelType.Normal ? wallet.GrowthBonus("SKILL_06") : 0;
            pending.battleGold.settlement = reward;
            pending.battleGold.talent = AccountGrowth.ApplyPercent(reward, bounty) - reward;
            AddSettlementExperience(ref pending.battleGold, level, wallet, true);
            if (!wallet.SetRunCheckpoint(pending)) return false;
            AwaitingConfirmation = true;
            BattleGold = pending.battleGold;
            return true;
        }

        internal bool ConfirmLevelVictory(BattleLevel level, V4CardCollection wallet)
        {
            if (!AwaitingConfirmation || level != ActiveLevel || !level.Continuous) return false;
            var snapshot = Snapshot(level.LevelId, false);
            if (!wallet.CompleteTalentLevelWithCheckpoint(level.RewardTier, 0, null, snapshot,
                    BattleGold.settlement, BattleGold.totalXp, BattleGold.talent, level.LevelId)) return false;
            EndRun();
            return true;
        }

        public bool SetEquippedMarbles(IReadOnlyList<string> marbleIds)
        {
            if (marbleIds == null || marbleIds.Count != 2) return false;
            if (marbleIds[0] == marbleIds[1] && marbleIds[0] != MarbleCatalog.Normal) return false;
            equippedMarbleIds.Clear();
            equippedMarbleIds.Add(MarbleCatalog.Get(marbleIds[0]).Id);
            equippedMarbleIds.Add(MarbleCatalog.Get(marbleIds[1]).Id);
            return true;
        }

        public bool ChooseOpeningCore(TriggerId triggerId)
        {
            if (triggerId == TriggerId.Chain || Triggers.HasPendingCore || Triggers.Installed.Count > 0) return false;
            Triggers.SetPendingCore(triggerId);
            return true;
        }

        // The saved active checkpoint is the authority for both payout and replay protection.
        private bool CanPayBattle(BattleLevel level, V4CardCollection collection)
        {
            if (level == null || ActiveLevel != level || V4CoreRewardPending || V4BossResultPending || PreparationPending ||
                AwaitingConfirmation || (!level.Continuous && v4CoreInstallations.Count != level.Number)) return false;
            var stored = collection?.RunCheckpoint;
            return collection == null || (stored != null && stored.territory == Progression.territoryId &&
                stored.level == level.Number && stored.continuous == level.Continuous &&
                (!level.Continuous || (stored.storeBattleId == StoreBattleId && !stored.awaitingConfirmation)) &&
                !stored.pendingCoreReward && !stored.pendingBossResult);
        }

        internal bool HasBattleGoldClaim(int source, V4CardCollection collection)
        {
            var stored = collection?.RunCheckpoint;
            return source == V4PinballBoard.GoldPeg
                ? goldPegClaimed || stored?.goldPegClaimed == true
                : goldKillClaims.Contains(source) || stored?.goldKillClaims?.Contains(source) == true;
        }

        internal bool TryRecordBattleGold(BattleLevel level, V4CardCollection collection,
            int enemyIndex, int amount, int lucky, BattleLevelType kind = BattleLevelType.Normal)
        {
            if (!CanPayBattle(level, collection) || HasBattleGoldClaim(enemyIndex, collection)) return false;
            var checkpoint = Snapshot(level.Number, pending: false);
            if (enemyIndex == V4PinballBoard.GoldPeg)
            {
                checkpoint.goldPegClaimed = true;
                checkpoint.battleGold.peg += amount;
            }
            else
            {
                checkpoint.goldKillClaims.Add(enemyIndex);
                checkpoint.battleGold.kill += amount;
                checkpoint.battleGold.lucky += lucky;
                int xp = AccountGrowth.Config.KillExperience(kind);
                if (kind == BattleLevelType.Boss) checkpoint.battleGold.bossKillXp += xp;
                else if (kind == BattleLevelType.Elite) checkpoint.battleGold.eliteKillXp += xp;
                else checkpoint.battleGold.normalKillXp += xp;
            }
            checkpoint.coins += amount + lucky;
            if (collection != null && !collection.CreditWithCheckpoint(amount + lucky, checkpoint))
                return false;
            BattleGold = checkpoint.battleGold;
            goldPegClaimed = checkpoint.goldPegClaimed;
            goldKillClaims = checkpoint.goldKillClaims;
            return true;
        }

        internal bool OpenV4Victory(BattleLevel level, V4CardCollection collection)
        {
            if (level?.Continuous == true || !CanPayBattle(level, collection)) return false;
            bool boss = level.Number == Progression.levels.Length;
            var checkpoint = Snapshot(level.Number, pending: !boss);
            checkpoint.pendingBossResult = boss;
            int reward = Progression.goldRewards?.ForResult(level.Number, true) ?? 0;
            AddSettlementExperience(ref checkpoint.battleGold, level, collection, true);
            if (collection != null)
            {
                int bounty = level.IsBossBattle ? collection.GrowthBonus("SKILL_07") :
                    level.Type == BattleLevelType.Normal ? collection.GrowthBonus("SKILL_06") : 0;
                int bonus = AccountGrowth.ApplyPercent(reward, bounty) - reward;
                if (!collection.CompleteTalentLevelWithCheckpoint(level.Number, 0,
                        boss ? Progression.territoryId : null, checkpoint, reward,
                        checkpoint.battleGold.totalXp, bonus)) return false;
            }
            else
            {
                checkpoint.battleGold.settlement = reward;
                checkpoint.coins += reward;
            }
            Effects.AddCoins(checkpoint.coins - Effects.Coins);
            BattleGold = checkpoint.battleGold;
            V4BossResultPending = boss;
            V4CoreRewardPending = !boss;
            return true;
        }

        internal bool CloseV4Defeat(BattleLevel level, V4CardCollection collection, bool eligible)
        {
            if (!CanPayBattle(level, collection)) return false;
            int reward = eligible
                ? Progression.goldRewards?.ForResult(level.RewardTier, false) ?? 0 : 0;
            var gold = BattleGold;
            AddSettlementExperience(ref gold, level, collection, false, eligible);
            if (collection != null && !collection.CreditWithCheckpoint(reward, null, gold.totalXp)) return false;
            gold.settlement = reward;
            Effects.AddCoins(reward);
            BattleGold = gold;
            EndRun();
            return true;
        }

        private static void AddSettlementExperience(ref V4BattleGold summary, BattleLevel level,
            V4CardCollection collection, bool won, bool eligible = true)
        {
            var growth = AccountGrowth.Config;
            summary.resultXp = Math.Max(0, won ? (level.IsBossBattle ? growth.bossWinXp : growth.normalWinXp)
                : eligible ? growth.defeatXp : 0);
            int earned = AccountGrowth.ApplyPercent(summary.KillXp + summary.resultXp,
                collection?.GrowthBonus("SKILL_05") ?? 0);
            summary.totalXp = Math.Min(earned, AccountGrowth.MaximumXp - (collection?.AccountTotalXP ?? 0));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            UnityEngine.Debug.Log($"[Growth XP] stage={level.Number} normal={summary.normalKillXp} " +
                $"elite={summary.eliteKillXp} boss={summary.bossKillXp} result={summary.resultXp} credited={summary.totalXp}");
#endif
        }

        internal bool TryRerollCore(V4CardCollection collection)
        {
            if (collection?.GrowthRank("TALENT_04") != 1 || CoreRerolled || ActiveLevel == null ||
                (!V4CoreRewardPending && v4CoreInstallations.Count != 0)) return false;
            var checkpoint = Snapshot(ActiveLevel.Number, V4CoreRewardPending);
            checkpoint.coreRerolled = true;
            checkpoint.rerolledAtLevel = ActiveLevel.Number;
            if (!collection.SetRunCheckpoint(checkpoint)) return false;
            CoreRerolled = true;
            RerolledAtLevel = checkpoint.rerolledAtLevel;
            return true;
        }

        internal bool FinishPreparation(V4CardCollection collection, int index = -1, V4PegKind kind = default)
        {
            if (!PreparationPending || PreparationUsed || ActiveLevel.Number != Progression.levels.Length ||
                index < -1 || index >= v4CoreInstallations.Count) return false;
            var checkpoint = Snapshot(ActiveLevel.Number, false);
            if (index >= 0)
            {
                var core = checkpoint.cores[index];
                if (!V4PinballBoard.IsCoreType(kind) || core.kind == kind) return false;
                core.kind = kind;
                checkpoint.cores[index] = core;
            }
            checkpoint.pendingPreparation = false;
            checkpoint.preparationUsed = true;
            if (collection != null && !collection.SetRunCheckpoint(checkpoint)) return false;
            if (index >= 0) v4CoreInstallations[index] = checkpoint.cores[index];
            PreparationPending = false;
            PreparationUsed = true;
            return true;
        }

        private void ResetBattleGold()
        {
            BattleGold = default;
            goldPegClaimed = false;
            goldKillClaims = new List<int>();
        }

        internal bool SaveV4CardProgress(V4CardCollection collection)
        {
            if (collection == null || ActiveLevel == null) return true;
            if (ActiveLevel.Continuous)
            {
                if (collection.RunCheckpoint?.storeBattleId != StoreBattleId) return false;
            }
            else if (v4CoreInstallations.Count != ActiveLevel.Number) return true;
            return collection.SetRunCheckpoint(Snapshot(ActiveLevel.Number, V4CoreRewardPending));
        }

        internal bool AddV4Core(BattleLevel level, V4CoreInstallation installation, V4CardCollection collection, int nextBaseAmmo = -1)
        {
            if (level == null || ActiveLevel != level || (!V4CoreRewardPending && (level.Number != 1 || v4CoreInstallations.Count != 0)) ||
                v4CoreInstallations.Count >= 5 || v4CoreInstallations.Exists(core => core.slot == installation.slot))
                return false;

            bool advance = V4CoreRewardPending;
            var checkpoint = Snapshot(level.Number + (advance ? 1 : 0), pending: false);
            if (advance)
            {
                checkpoint.battleGold = default;
                checkpoint.goldKillClaims.Clear();
                checkpoint.goldPegClaimed = false;
                checkpoint.battleSeed = Guid.NewGuid().GetHashCode();
                checkpoint.storeBattleId = Guid.NewGuid().ToString("N");
                checkpoint.pendingPreparation = checkpoint.level == Progression.levels.Length &&
                    collection?.GrowthRank("TALENT_05") == 1 && !PreparationUsed;
                if (nextBaseAmmo >= 0)
                {
                    var growth = AccountGrowth.Config;
                    int carry = collection?.GrowthRank("TALENT_03") == 1 ? growth.tacticalCarryAmmo : growth.carryAmmo;
                    int capacity = V4PinballBoard.AmmoCapacityFor(nextBaseAmmo, collection);
                    checkpoint.ammo = Math.Min(capacity, nextBaseAmmo + Math.Min(Effects.V4Ammo, Math.Max(0, carry)));
                }
            }
            checkpoint.cores.Add(installation);
            if (collection != null && !collection.SetRunCheckpoint(checkpoint)) return false;
            v4CoreInstallations.Add(installation);
            if (advance)
            {
                ResetBattleGold();
                BattleSeed = checkpoint.battleSeed;
                StoreBattleId = checkpoint.storeBattleId;
                PreparationPending = checkpoint.pendingPreparation;
                if (checkpoint.ammo >= 0) Effects.SetV4Ammo(checkpoint.ammo);
            }
            V4CoreRewardPending = false;
            return true;
        }

        internal bool TryRestoreV4Checkpoint(V4RunCheckpoint checkpoint, V4CardCatalog catalog)
        {
            if (checkpoint == null || checkpoint.continuous) return false;
            var progression = BattleProgression.Find(checkpoint.territory);
            if (progression == null || checkpoint.level < 1 ||
                checkpoint.level > progression.levels.Length || checkpoint.cores == null ||
                checkpoint.cores.Count > 5 ||
                (checkpoint.cores.Count != checkpoint.level &&
                    !(checkpoint.level == 1 && checkpoint.coreRerolled && checkpoint.cores.Count == 0)) ||
                (checkpoint.pendingCoreReward && checkpoint.level == progression.levels.Length) ||
                (checkpoint.pendingBossResult && checkpoint.level != progression.levels.Length) ||
                (checkpoint.pendingPreparation && (checkpoint.level != progression.levels.Length ||
                    checkpoint.preparationUsed || checkpoint.pendingBossResult || checkpoint.pendingCoreReward)))
                return false;

            var slots = new HashSet<int>();
            foreach (var core in checkpoint.cores)
                if (core.slot < 0 || core.slot >= 5 || !slots.Add(core.slot) ||
                    !V4PinballBoard.IsCoreType(core.kind) ||
                    float.IsNaN(core.designPosition.x) || float.IsNaN(core.designPosition.y) ||
                    float.IsInfinity(core.designPosition.x) || float.IsInfinity(core.designPosition.y))
                    return false;

            StartNewRun(progression);
            ActiveLevel = Progression.LevelAt(checkpoint.level);
            CompletedLevels = checkpoint.level - 1;
            foreach (var savedCore in checkpoint.cores)
            {
                var core = savedCore;
                core.designPosition = V4PinballSettings.ResolveCorePosition(core.designPosition);
                v4CoreInstallations.Add(core);
            }
            CoreRerolled = checkpoint.coreRerolled;
            RerolledAtLevel = checkpoint.rerolledAtLevel;
            PreparationPending = checkpoint.pendingPreparation;
            PreparationUsed = checkpoint.preparationUsed;
            if (checkpoint.battleSeed != 0) BattleSeed = checkpoint.battleSeed;
            StoreBattleId = checkpoint.storeBattleId ?? $"legacy:{checkpoint.territory}:{checkpoint.level}:{checkpoint.battleSeed}";
            V4CoreRewardPending = checkpoint.pendingCoreReward;
            V4BossResultPending = checkpoint.pendingBossResult;
            if (checkpoint.ammo >= 0) Effects.SetV4Ammo(checkpoint.ammo);
            Effects.AddCoins(checkpoint.coins);
            BattleGold = checkpoint.battleGold;
            goldKillClaims = checkpoint.goldKillClaims == null ? new List<int>() : new List<int>(checkpoint.goldKillClaims);
            goldPegClaimed = checkpoint.goldPegClaimed;
            RestoreCards(checkpoint, catalog);
            return true;
        }

        private void RestoreCards(V4RunCheckpoint checkpoint, V4CardCatalog catalog)
        {
            V4Cards.RestoreRanks(checkpoint.cards, catalog, checkpoint.extraChoice);
            V4Cards.RewardsClaimed = Math.Max(0, checkpoint.cardRewardsClaimed);
            long legacyPoints = Math.Min(checkpoint.cardChargePoints, long.MaxValue / V4RunCards.ChargeUnitsPerPoint);
            // V2.1 checkpoints omitted the threshold and used four points per reward.
            V4Cards.SetChargeThreshold(checkpoint.cardChargeThresholdUnits > 0
                ? checkpoint.cardChargeThresholdUnits : 4 * V4RunCards.ChargeUnitsPerPoint);
            V4Cards.RestoreChargeUnits(checkpoint.cardChargeUnits != 0
                ? checkpoint.cardChargeUnits : Math.Max(0L, legacyPoints) * V4RunCards.ChargeUnitsPerPoint);
        }

        private V4RunCheckpoint Snapshot(int level, bool pending) => new V4RunCheckpoint
        {
            territory = Progression.territoryId,
            continuous = ActiveLevel.Continuous,
            startedBattle = this.startedBattle,
            awaitingConfirmation = AwaitingConfirmation,
            level = level,
            pendingCoreReward = pending,
            pendingBossResult = V4BossResultPending,
            cardChargeUnits = V4Cards.ChargeUnits,
            cardChargeThresholdUnits = V4Cards.ChargeThresholdUnits,
            cardRewardsClaimed = V4Cards.RewardsClaimed,
            ammo = Effects.HasV4AmmoInventory ? Effects.V4Ammo : -1,
            coins = Effects.Coins,
            cores = new List<V4CoreInstallation>(v4CoreInstallations),
            cards = V4Cards.CaptureRanks(),
            extraChoice = V4Cards.ExtraChoicePending,
            battleGold = BattleGold,
            goldKillClaims = new List<int>(goldKillClaims),
            goldPegClaimed = goldPegClaimed,
            coreRerolled = CoreRerolled, rerolledAtLevel = RerolledAtLevel, pendingPreparation = PreparationPending,
            preparationUsed = PreparationUsed, battleSeed = BattleSeed, storeBattleId = StoreBattleId
        };

        public bool CompleteLevel(BattleLevel level)
        {
            if (level == null || level.Continuous || ActiveLevel != level || V4CoreRewardPending) return false;
            CompletedLevels++;
            ActiveLevel = CompletedLevels < Progression.levels.Length
                ? Progression.LevelAt(CompletedLevels + 1) : null;
            if (ActiveLevel == null)
            {
                v4CoreInstallations.Clear();
                V4BossResultPending = false;
                V4Cards.Reset();
            }
            return true;
        }

        public void EndRun()
        {
            ActiveLevel = null;
            v4CoreInstallations.Clear();
            V4CoreRewardPending = false;
            V4BossResultPending = AwaitingConfirmation = false;
            V4Cards.Reset();
        }
    }
}
