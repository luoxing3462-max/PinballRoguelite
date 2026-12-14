using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class V4ShopCard
    {
        public string id, name, category, description, rarity, status, icon;
        public int price, maxRank;
        public bool defaultUnlocked, implemented, canDraw;
        public float amount, duration, radius, chance;
        public string effectType, requiredPeg, requiredCardId, previousDescription;
        public int threshold, limit;
        public bool affectsLaterMarbles;
    }

    [Serializable]
    public sealed class V4CardCatalog
    {
        public V4ShopCard[] cards;
        public static V4CardCatalog Load()
        {
            TextAsset source = Resources.Load<TextAsset>("Gameplay/V4CardCatalog");
            var catalog = source != null ? JsonUtility.FromJson<V4CardCatalog>(source.text) : null;
            if (catalog?.cards == null || catalog.cards.Length != 32 ||
                catalog.cards.Select(card => card.id).Distinct().Count() != 32)
                throw new InvalidDataException("The V4 catalogue must contain 32 unique cards.");
            return catalog;
        }
    }

    public sealed class V4CardCollection
    {
        [Serializable]
        private sealed class Save
        {
            public int gold;
            public PlayerProfile profile;
            public StoreSave store;
            public int accountLevel, accountTotalXP, availableSkillPoints, skillTreeSaveVersion;
            public List<TalentRank> skillLevels;
            public List<string> unlockedCoreTalents;
            public int clearedTalentLevel;
            public List<string> clearedTerritories;
            public int levelSaveVersion, highestUnlockedLevel;
            public V4RunCheckpoint legacyCheckpoint;
            public double talentGoldRemainder;
            public V4RunCheckpoint runCheckpoint;
            public List<TalentRank> talents;
            public List<string> purchased = new List<string>();
        }

        [Serializable]
        private sealed class TalentRank
        {
            public string id;
            public int rank;

        }

        private readonly string path;
        private Save data;
        public V4CardCatalog Catalog { get; }
        public int Gold => data.gold;
        public int HighestUnlockedLevel => data.highestUnlockedLevel;

        private void MigrateLevelProgress()
        {
            if (data.levelSaveVersion > 1) throw new InvalidDataException("Unsupported level save version.");
            if (data.levelSaveVersion == 1)
            {
                data.highestUnlockedLevel = Math.Max(1, data.highestUnlockedLevel);
                return;
            }
            int highest = 1;
            int offset = 0;
            var old = data.runCheckpoint;
            foreach (var theme in BattleProgression.Chapters)
            {
                int length = theme.levels.Length;
                if (HasClearedTerritory(theme.territoryId)) highest = Math.Max(highest, offset + length + 1);
                if (old?.territory == theme.territoryId && old.level >= 1 && old.level <= length)
                {
                    int cleared = old.pendingCoreReward || old.pendingBossResult ? 1 : 0;
                    highest = Math.Max(highest, offset + old.level + cleared);
                }
                offset += length;
            }
            // A legacy local talent high-water mark alone does not identify a territory.
            data.highestUnlockedLevel = Math.Max(highest, 1 + Math.Clamp(data.clearedTalentLevel, 0, 5));
            data.levelSaveVersion = 1;
            data.legacyCheckpoint = old;
            data.runCheckpoint = null;
        }
        public PlayerProfile Profile => data.profile;
        private StoreRuntime storeRuntime;
        public StoreRuntime Store => storeRuntime ??= new StoreRuntime(this);

        public void ConfigureStoreAdapters(IStorePaymentService payments, IRewardedAdService ads, IStoreClock clock = null)
        {
            if (storeRuntime != null) throw new InvalidOperationException("Configure the store before opening any store surfaces.");
            storeRuntime = new StoreRuntime(this, clock: clock, payments: payments, ads: ads);
        }
        internal StoreSave StoreData => data.store;
        public bool OwnsStoreCosmetic(string id) => Array.IndexOf(StoreData.cosmetics, id) >= 0;
        public bool OwnsStoreProduct(string id) => Array.IndexOf(StoreData.purchased, id) >= 0;
        internal bool HasStoreClaim(string key) => Array.Exists(StoreData.claims, item => item.key == key);

        internal bool IsProfileCosmeticUnlocked(ProfileCosmetic item, bool frame) =>
            item != null && (item.unlocked || OwnsStoreCosmetic((frame ? "frame:" : "avatar:") + item.id));

        private StoreSave CopyStore() => new StoreSave
        {
            cosmetics = StoreData.cosmetics,
            purchased = StoreData.purchased,
            claims = StoreData.claims,
            pending = StoreData.pending,
            lastCheckInUtcDay = StoreData.lastCheckInUtcDay,
            checkInDays = StoreData.checkInDays
        };

        internal bool SetStorePending(string reference, string sku, bool pending)
        {
            var existing = Array.Find(StoreData.pending, item => item.reference == reference);
            if (existing != null && existing.product != sku) return false;
            if ((existing != null) == pending) return true;
            var next = CopySave();
            next.store = CopyStore();
            next.store.pending = pending ? next.store.pending.Append(new StorePendingOrder
                { reference = reference, product = sku }).ToArray()
                : Array.FindAll(next.store.pending, entry => entry.reference != reference);
            return TryCommit(next);
        }

        internal StoreResult GrantStoreReward(string key, string source, string reference,
            StoreReward reward, int utcDay, string singleSku = null, bool checkIn = false, string pendingReference = null)
        {
            if (reward == null || reward.gold < 0) return StoreResult.Failed;
            var pending = Array.Find(StoreData.pending, order => order.reference == pendingReference);
            if (pending != null && pending.product != reference) return StoreResult.Failed;

            bool duplicate = HasStoreClaim(key) || (singleSku != null && OwnsStoreProduct(singleSku));
            if (duplicate && pending == null) return StoreResult.Duplicate;
            if (checkIn && utcDay <= StoreData.lastCheckInUtcDay) return StoreResult.Locked;
            var next = CopySave();
            next.store = CopyStore();
            if (pending != null)
                next.store.pending = Array.FindAll(next.store.pending, order => order.reference != pendingReference);
            if (!duplicate)
            {
                next.gold = (int)Math.Min(int.MaxValue, (long)Gold + reward.gold);
                if (reward.cosmetics != null)
                    next.store.cosmetics = next.store.cosmetics.Union(reward.cosmetics.Where(id => !string.IsNullOrWhiteSpace(id))).ToArray();
                if (singleSku != null) next.store.purchased = next.store.purchased.Append(singleSku).ToArray();
                next.store.claims = next.store.claims.Append(new StoreRecord
                    { key = key, source = source, reference = reference, utcDay = utcDay }).ToArray();
                if (checkIn)
                {
                    next.store.checkInDays++;
                    next.store.lastCheckInUtcDay = utcDay;
                }
            }
            if (!TryCommit(next)) return StoreResult.Failed;
            return duplicate ? StoreResult.Duplicate : StoreResult.Success;
        }
        internal event Action AccountExperienceChanged;

        internal bool EnsurePlayerProfile()
        {
            if (!string.IsNullOrWhiteSpace(Profile.ProfileId)) return true;
            var next = CopySave();
            next.profile = PlayerProfile.Normalize(Profile, createId: true, OwnsStoreCosmetic);
            return TryCommit(next);
        }

        internal bool TryUpdateProfile(string displayName = null, string avatarId = null,
            string frameId = null, string regionCode = null)
        {
            var current = Profile;
            var catalog = ProfileCatalog.Instance;
            string name = current.DisplayName;
            if ((displayName != null && !PlayerProfile.TryNormalizeName(displayName, out name)) ||
                (avatarId != null && !IsProfileCosmeticUnlocked(catalog.FindAvatar(avatarId), false)) ||
                (frameId != null && !IsProfileCosmeticUnlocked(catalog.FindFrame(frameId), true)) ||
                (regionCode != null && !PlayerProfile.IsRegionCode(regionCode))) return false;

            string avatar = avatarId ?? current.SelectedAvatarId;
            string frame = frameId ?? current.SelectedAvatarFrameId;
            string region = regionCode ?? current.RegionCode;
            if (name == current.DisplayName && avatar == current.SelectedAvatarId &&
                frame == current.SelectedAvatarFrameId && region == current.RegionCode) return true;
            var next = CopySave();
            next.profile = PlayerProfile.Normalize(new PlayerProfile(current.ProfileId, name, avatar, frame, region),
                createId: true, OwnsStoreCosmetic);
            return TryCommit(next);
        }
        public int AccountTotalXP => data.accountTotalXP;
        public int AccountLevel => data.accountLevel;
        public int AvailableSkillPoints => data.availableSkillPoints;
        public int GrowthRank(string id) => data.unlockedCoreTalents.Contains(id) ? 1 :
            data.skillLevels.Find(entry => entry.id == id)?.rank ?? 0;
        internal int GrowthBonus(string id) => GrowthRank(id) * AccountGrowth.Config.Find(id).perRank;

        public bool TrySpendSkillPoint(string id)
        {
            var node = AccountGrowth.Config.Find(id);
            if (node == null || AccountLevel < AccountGrowth.Config.RequiredLevel(node) ||
                AvailableSkillPoints < 1 || GrowthRank(id) >= node.maxRank) return false;
            var next = CopySave();
            if (node.core)
                next.unlockedCoreTalents = new List<string>(data.unlockedCoreTalents) { id };
            else
            {
                next.skillLevels = new List<TalentRank>(data.skillLevels);
                next.skillLevels.RemoveAll(entry => entry.id == id);
                next.skillLevels.Add(new TalentRank { id = id, rank = GrowthRank(id) + 1 });
            }
            NormalizeGrowth(next);
            return TryCommit(next);
        }

        private static void NormalizeGrowth(Save save)
        {
            var growth = AccountGrowth.Config;
            save.accountTotalXP = Math.Max(0, Math.Min(AccountGrowth.MaximumXp, save.accountTotalXP));
            save.accountLevel = AccountGrowth.LevelForXp(save.accountTotalXP);
            int remaining = save.accountLevel - 1;
            var ranks = new List<TalentRank>();
            var cores = new List<string>();
            foreach (var node in growth.nodes)
            {
                if (remaining == 0 || growth.RequiredLevel(node) > save.accountLevel) continue;
                if (node.core && save.unlockedCoreTalents?.Contains(node.id) == true)
                {
                    cores.Add(node.id);
                    remaining--;
                }
                else if (!node.core)
                {
                    int rank = save.skillLevels?.Find(entry => entry != null && entry.id == node.id)?.rank ?? 0;
                    rank = Math.Min(remaining, Math.Min(node.maxRank, rank));
                    if (rank <= 0) continue;
                    ranks.Add(new TalentRank { id = node.id, rank = rank });
                    remaining -= rank;
                }
            }
            save.skillLevels = ranks;
            save.unlockedCoreTalents = cores;
            save.availableSkillPoints = remaining;
            save.skillTreeSaveVersion = AccountGrowth.SaveVersion;
        }

        private static void AddExperience(Save save, int xp)
        {
            save.accountTotalXP = (int)Math.Min(AccountGrowth.MaximumXp, (long)save.accountTotalXP + Math.Max(xp, 0));
            save.accountLevel = AccountGrowth.LevelForXp(save.accountTotalXP);
            save.availableSkillPoints = save.accountLevel - 1 - save.skillLevels.Sum(node => node.rank) -
                save.unlockedCoreTalents.Count;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool DebugAwardGrowthXp(int xp)
        {
            var next = CopySave();
            AddExperience(next, xp);
            return TryCommit(next);
        }

        public bool DebugRefundGrowthSkills()
        {
            var next = CopySave();
            next.skillLevels = null;
            next.unlockedCoreTalents = null;
            NormalizeGrowth(next);
            return TryCommit(next);
        }

        public bool DebugResetGrowth()
        {
            var next = CopySave();
            next.accountTotalXP = 0;
            NormalizeGrowth(next);
            return TryCommit(next);
        }
#endif
        private V4TalentCatalog talentCatalog;
        public V4TalentCatalog Talents => talentCatalog ??= V4TalentCatalog.Load();
        public int ClearedTalentLevel => data.clearedTalentLevel;
        public int TotalBasicTalentRanks => Talents.basics.Sum(node => TalentLevel(node.id));
        public int TalentLevel(string id) => data.talents?.Find(entry => entry.id == id)?.rank ?? 0;
        public float TalentBonus(string id) => TalentLevel(id) * Array.Find(Talents.basics, node => node.id == id).perRank;

        public string TalentRestriction(V4TalentNode node)
        {
            if (!node.available || (node.price > 0 && node.id != "magazine" && node.id != "split-awakening")) return GameText.Tr("锁定 · 尚未开放");
            if (TalentLevel(node.id) >= node.maxRank) return node.price > 0 ? GameText.Tr("已解锁") : GameText.Tr("已满级");
            if (TotalBasicTalentRanks < node.requiredUpgrades || ClearedTalentLevel < node.requiredClearedLevel)
                return GameText.Format("锁定 · 基础升级 {0}/{1}，通关 LV {2}/{3}", TotalBasicTalentRanks,
                    node.requiredUpgrades, ClearedTalentLevel, node.requiredClearedLevel);
            return null;
        }

        public bool TryUpgradeTalent(string id, out string message)
        {
            V4TalentNode node = Array.Find(Talents.basics, entry => entry.id == id) ??
                Array.Find(Talents.stages, entry => entry.id == id);
            message = node == null ? GameText.Tr("无效天赋") : TalentRestriction(node);
            if (message != null) return false;
            int rank = TalentLevel(id);
            int price = Talents.Price(node, rank);
            if (Gold < price)
            {
                message = GameText.Tr("金币不足");
                return false;
            }

            Save next = CopySave();
            next.gold -= price;
            next.talents = next.talents == null ? new List<TalentRank>() : new List<TalentRank>(next.talents);
            next.talents.RemoveAll(entry => entry.id == id);
            next.talents.Add(new TalentRank { id = id, rank = rank + 1 });
            bool saved = TryCommit(next);
            message = saved ? (node.price > 0 ? GameText.Tr("已解锁") : GameText.Tr("升级成功")) : GameText.Tr("保存失败，请重试");
            return saved;
        }

        public bool HasClearedTerritory(string id) => data.clearedTerritories?.Contains(id) == true;
        public bool IsEndlessUnlocked
        {
            get
            {
                var chapters = BattleProgression.Chapters;
                return HasClearedTerritory(chapters[chapters.Count - 1].territoryId);
            }
        }

        internal V4RunCheckpoint RunCheckpoint => data.runCheckpoint;

        internal bool SetRunCheckpoint(V4RunCheckpoint checkpoint)
        {
            if (data.runCheckpoint == null && checkpoint == null) return true;
            Save next = CopySave();
            next.runCheckpoint = checkpoint;
            return TryCommit(next);
        }

        public bool CompleteTalentLevel(int localLevel, int levelGold, string clearedTerritory = null) =>
            CompleteTalentLevelWithCheckpoint(localLevel, levelGold, clearedTerritory, data.runCheckpoint);

        internal bool CompleteTalentLevelWithCheckpoint(int localLevel, int levelGold, string clearedTerritory,
            V4RunCheckpoint checkpoint, int winGold = -1, int experience = 0, int growthGold = -1, int completedLevel = 0)
        {
            Save next = CopySave();
            next.runCheckpoint = checkpoint;
            if (completedLevel > 0)
            {
                if (completedLevel != HighestUnlockedLevel || completedLevel == int.MaxValue ||
                    checkpoint == null || data.runCheckpoint == null || !data.runCheckpoint.continuous ||
                    data.runCheckpoint.storeBattleId != checkpoint.storeBattleId ||
                    !data.runCheckpoint.awaitingConfirmation || data.runCheckpoint.level != completedLevel) return false;
                next.highestUnlockedLevel = completedLevel + 1;
                next.runCheckpoint = null;
            }
            next.clearedTalentLevel = Math.Max(ClearedTalentLevel, localLevel);
            if (!string.IsNullOrEmpty(clearedTerritory) && !HasClearedTerritory(clearedTerritory))
            {
                next.clearedTerritories = data.clearedTerritories == null
                    ? new List<string>() : new List<string>(data.clearedTerritories);
                next.clearedTerritories.Add(clearedTerritory);
            }
            // Round only when paying whole coins; carry the fractional gold into future wins.
            double bonus = growthGold >= 0 ? growthGold : data.talentGoldRemainder + Math.Max(0, levelGold) * (double)TalentBonus("gold");
            if (experience > 0) AddExperience(next, experience);
            int whole = (int)Math.Min(int.MaxValue, Math.Floor(bonus + 0.000001d));
            if (growthGold < 0) next.talentGoldRemainder = Math.Max(0, bonus - whole);
            next.gold = (int)Math.Min(int.MaxValue, (long)Gold + whole + Math.Max(0, winGold));
            if (winGold >= 0 && checkpoint != null)
            {
                checkpoint.battleGold.settlement = Math.Min(winGold, next.gold - Gold);
                checkpoint.battleGold.talent = next.gold - Gold - checkpoint.battleGold.settlement;
                checkpoint.coins += checkpoint.battleGold.settlement + checkpoint.battleGold.talent;
            }
            if (next.clearedTalentLevel == ClearedTalentLevel && next.clearedTerritories == data.clearedTerritories && next.gold == Gold &&
                next.talentGoldRemainder == data.talentGoldRemainder && next.runCheckpoint == data.runCheckpoint) return true;
            return TryCommit(next);
        }

        private Save CopySave() => new Save
        {
            levelSaveVersion = data.levelSaveVersion, highestUnlockedLevel = data.highestUnlockedLevel,
            legacyCheckpoint = data.legacyCheckpoint,
            gold = data.gold,
            profile = data.profile,
            store = data.store,
            accountLevel = data.accountLevel, accountTotalXP = data.accountTotalXP,
            availableSkillPoints = data.availableSkillPoints, skillTreeSaveVersion = data.skillTreeSaveVersion,
            skillLevels = data.skillLevels, unlockedCoreTalents = data.unlockedCoreTalents,
            purchased = data.purchased,
            talents = data.talents,
            clearedTalentLevel = data.clearedTalentLevel,
            clearedTerritories = data.clearedTerritories,
            runCheckpoint = data.runCheckpoint,
            talentGoldRemainder = data.talentGoldRemainder
        };

        public V4CardCollection(V4CardCatalog catalog, string path)
        {
            Catalog = catalog;
            this.path = path;
            data = File.Exists(path) ? JsonUtility.FromJson<Save>(File.ReadAllText(path)) : new Save();
            if (data == null || data.purchased == null || data.gold < 0)
                throw new InvalidDataException("The V4 card collection save is invalid.");
            if (data.skillTreeSaveVersion > AccountGrowth.SaveVersion)
                throw new InvalidDataException("This account growth save was created by a newer game version.");
            MigrateLevelProgress();
            NormalizeGrowth(data);
            data.store ??= new StoreSave();
            data.store.cosmetics ??= Array.Empty<string>();
            data.store.purchased ??= Array.Empty<string>();
            data.store.claims = Array.FindAll(data.store.claims ?? Array.Empty<StoreRecord>(), item => item != null);
            data.store.pending = Array.FindAll(data.store.pending ?? Array.Empty<StorePendingOrder>(), item => item != null);
            data.store.checkInDays = Mathf.Clamp(data.store.checkInDays, 0, 7);
            data.profile = PlayerProfile.Normalize(data.profile, createId: false, OwnsStoreCosmetic);
        }

        public bool IsUnlocked(V4ShopCard card) => card.defaultUnlocked || data.purchased.Contains(card.id);

        public bool TryPurchase(V4ShopCard card, out string message)
        {
            card = card == null ? null : Array.Find(Catalog.cards, entry => entry.id == card.id);
            if (card == null || !card.implemented || !card.canDraw || card.price < 0)
            {
                message = GameText.Tr("暂不可购买");
                return false;
            }
            if (IsUnlocked(card))
            {
                message = GameText.Tr("已拥有");
                return false;
            }
            if (Gold < card.price)
            {
                message = GameText.Tr("金币不足");
                return false;
            }
            Save next = CopySave();
            next.gold -= card.price;
            next.purchased = new List<string>(data.purchased) { card.id };
            bool saved = TryCommit(next);
            message = saved ? GameText.Tr("已解锁，可在出征中抽到") : GameText.Tr("保存失败，请重试");
            return saved;
        }

        public bool Credit(int amount) =>
            amount <= 0 || CreditWithCheckpoint(amount, data.runCheckpoint);

        internal bool CreditWithCheckpoint(int amount, V4RunCheckpoint checkpoint, int experience = 0)
        {
            Save next = CopySave();
            next.gold = (int)Math.Min(int.MaxValue, (long)Gold + Math.Max(0, amount));
            if (experience > 0) AddExperience(next, experience);
            next.runCheckpoint = checkpoint;
            return TryCommit(next);
        }

        private bool TryCommit(Save next)
        {
            string pending = path + ".pending";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(pending, JsonUtility.ToJson(next));
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
            }
            catch (IOException error)
            {
                Debug.LogWarning($"[V4 Collection] Save failed: {error.Message}");
                return false;
            }
            catch (UnauthorizedAccessException error)
            {
                Debug.LogWarning($"[V4 Collection] Save failed: {error.Message}");
                return false;
            }

            bool xpChanged = data.accountTotalXP != next.accountTotalXP;
            data = next;
            if (xpChanged) AccountExperienceChanged?.Invoke();
            return true;
        }
    }

    public sealed class V4RunCards
    {
        private readonly Dictionary<string, (V4ShopCard card, int rank)> cards =
            new Dictionary<string, (V4ShopCard, int)>();
        public bool ExtraChoicePending { get; private set; }
        internal int RewardsClaimed { get; set; }
        // A quarter point is the smallest stored unit. Full rewards and overflow share one balance.
        internal const int ChargeUnitsPerPoint = 4;
        internal long ChargeUnits { get; private set; }
        internal long ChargeThresholdUnits { get; private set; }

        internal void SetChargeThreshold(long units)
        {
            if (ChargeThresholdUnits > 0 && units != ChargeThresholdUnits)
            {
                // Reprice earned rewards separately so a higher threshold cannot revoke them.
                long pending = ChargeUnits / ChargeThresholdUnits;
                long remainder = ChargeUnits % ChargeThresholdUnits;
                ChargeUnits = pending > (long.MaxValue - remainder) / units
                    ? long.MaxValue : pending * units + remainder;
            }
            ChargeThresholdUnits = units;
        }

        internal void AddChargeUnits(long units) =>
            ChargeUnits += Math.Min(long.MaxValue - ChargeUnits, Math.Max(0L, units));

        internal void RestoreChargeUnits(long units) => ChargeUnits = Math.Max(0L, units);

        internal bool TrySpendChargeUnits(long required)
        {
            if (ChargeUnits < required) return false;
            ChargeUnits -= required;
            return true;
        }

        public void Reset()
        {
            cards.Clear();
            ExtraChoicePending = false;
            RewardsClaimed = 0;
            ChargeUnits = 0;
            ChargeThresholdUnits = 0;
        }
        internal List<V4RunCardRank> CaptureRanks()
        {
            var ranks = new List<V4RunCardRank>(cards.Count);
            foreach (var entry in cards)
                ranks.Add(new V4RunCardRank { id = entry.Key, rank = entry.Value.rank });
            return ranks;
        }

        internal void RestoreRanks(List<V4RunCardRank> ranks, V4CardCatalog catalog, bool extraChoice)
        {
            Reset();
            if (ranks == null || catalog == null) return;
            foreach (var entry in ranks)
            {
                var card = Array.Find(catalog.cards, item => item.id == entry.id);
                if (card == null || !card.implemented || !card.canDraw || entry.rank <= 0) continue;
                cards[card.id] = (card, Math.Min(card.maxRank, entry.rank));
            }
            ExtraChoicePending = extraChoice && cards.ContainsKey("CARD_31");
        }

        public int Rank(string id) => cards.TryGetValue(id, out var value) ? value.rank : 0;
        public V4ShopCard Effect(string id) => cards.TryGetValue(id, out var value) ? value.card : null;
        public float Amount(string id) => (Effect(id)?.amount ?? 0f) * Rank(id);

        public V4ShopCard[] Draw(V4CardCollection collection, System.Random random,
            Func<V4ShopCard, bool> meetsBattleConditions = null)
        {
            var eligible = new List<V4ShopCard>();
            int locked = 0, inactive = 0, atLimit = 0, conditions = 0;
            foreach (V4ShopCard card in collection.Catalog.cards)
            {
                if (!collection.IsUnlocked(card)) locked++;
                else if (!card.implemented || !card.canDraw) inactive++;
                else if (!CanChoose(card)) atLimit++;
                else if (meetsBattleConditions != null && !meetsBattleConditions(card)) conditions++;
                else eligible.Add(card);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (eligible.Count < 3)
                Debug.Log($"[V4CardPool] eligible={eligible.Count} locked={locked} inactive={inactive} " +
                    $"rankOrOneTimeLimit={atLimit} unmetBoardConditions={conditions}");
#endif
            int count = Math.Min(ExtraChoicePending ? 4 : 3, eligible.Count);
            var offers = new V4ShopCard[count];
            for (int i = 0; i < count; i++)
            {
                int index = random.Next(eligible.Count);
                offers[i] = eligible[index];
                eligible.RemoveAt(index);
            }
            return offers;
        }

        private bool CanChoose(V4ShopCard card) => card != null && card.implemented && card.canDraw &&
            Rank(card.id) < card.maxRank && (card.id != "CARD_31" || !ExtraChoicePending);

        public bool ClaimReward(V4ShopCard card)
        {
            bool consumeExtraChoice = ExtraChoicePending;
            if (!Choose(card)) return false;
            if (consumeExtraChoice) ExtraChoicePending = false;
            RewardsClaimed++;
            return true;
        }

        public bool Choose(V4ShopCard card)
        {
            if (!CanChoose(card)) return false;
            cards[card.id] = (card, Rank(card.id) + 1);
            if (card.id == "CARD_31") ExtraChoicePending = true;
            return true;
        }
    }
}
