using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public enum BattleLevelType { Normal, Elite, Boss = 5 }

    public sealed class BattleLevel
    {
        public int Number { get; }
        public int LevelId => Number;
        public int Layer => RewardTier - 1;
        internal BattleProgression Theme { get; set; }
        internal bool Continuous => Theme != null;
        internal int LayoutSeed, GeneratorVersion, PegCount, MinimumSpacing, Attempts, RewardTier;
        public BattleLevelType Type { get; }
        public ChapterEncounter Encounter { get; }
        public bool IsBossBattle => Type == BattleLevelType.Boss || !string.IsNullOrEmpty(Encounter?.bossId);

        public BattleLevel(int number, BattleLevelType type, ChapterEncounter encounter = null)
        {
            Number = RewardTier = number;
            Type = type;
            Encounter = encounter;
        }
    }

    [Serializable]
    internal struct V4BattleGold
    {
        public int peg, kill, lucky, settlement, talent;
        public int normalKillXp, eliteKillXp, bossKillXp, resultXp, totalXp;
        public int KillXp => normalKillXp + eliteKillXp + bossKillXp;

        public int Immediate => peg + kill + lucky;
        public string Summary(bool won, int wallet) =>
            GameText.Format("金币柱 +{0}    击杀 +{1}    幸运金币 +{2}", peg, kill, lucky) + "\n" +
            GameText.Format("{0} +{1}    天赋 +{2}", GameText.Tr(won ? "胜利奖励" : "失败补偿"), settlement, talent) + "\n" +
            GameText.Format("本场 +{0}    钱包 {1}", Immediate + settlement + talent, wallet) +
            (GameText.IsEnglish ? $"\nXP +{totalXp} · Kills {KillXp} · Result {resultXp}" :
                $"\n经验 +{totalXp} · 击杀 {KillXp} · 结算 {resultXp}");
    }

    [Serializable]
    public sealed class V4GoldRewards
    {
        [Min(0)] public int normalKill, eliteKill, bossKill;
        [Min(0)] public int pegMinimum = 1, pegMaximum = 3;

        public int RollPeg(System.Random random)
        {
            int minimum = Math.Clamp(pegMinimum, 0, int.MaxValue - 1);
            int maximum = Math.Clamp(pegMaximum, minimum, int.MaxValue - 1);
            return random.Next(minimum, maximum + 1);
        }
        public int[] victory, defeat;

        public int ForKill(BattleLevelType kind) => Math.Max(0, kind switch
        {
            BattleLevelType.Boss => bossKill,
            BattleLevelType.Elite => eliteKill,
            _ => normalKill
        });

        public int ForResult(int level, bool won)
        {
            int[] table = won ? victory : defeat;
            return table != null && level >= 1 && level <= table.Length ? Math.Max(0, table[level - 1]) : 0;
        }
    }

    [Serializable]
    public sealed class ChapterMonster
    {
        public string id, displayName;
        public string LocalizedName => GameText.Tr(displayName);
        public int appearance, health, shield;
        public float scale = 1f;
        public BattleLevelType kind;
        public int shieldRefreshEveryShots, maxShieldRefreshes, summonLimit;
    }

    [Serializable]
    public sealed class ChapterEncounter
    {
        public string bossId;
        public int bossHealthOverride, healthBonus;
        public float bossScaleOverride;
        public string[] elitePool, normalPool;
        public int eliteMin, eliteMax, normalMin, normalMax;

        internal List<ChapterMonster> Roll(System.Random random)
        {
            var monsters = new List<ChapterMonster>();
            if (!string.IsNullOrEmpty(bossId)) monsters.Add(BattleProgression.Monster(bossId));
            Add(elitePool, eliteMin, eliteMax, true);
            Add(normalPool, normalMin, normalMax, false);
            return monsters;

            void Add(string[] pool, int min, int max, bool randomize)
            {
                if (pool == null || pool.Length == 0) return;
                int count = random.Next(min, max + 1);
                int start = randomize ? random.Next(pool.Length) : 0;
                for (int i = 0; i < count; i++)
                    monsters.Add(BattleProgression.Monster(pool[(start + i) % pool.Length]));
            }
        }
    }

    [Serializable]
    public sealed class BattleProgression
    {
        [Serializable]
        private sealed class Catalog
        {
            public BattleProgression[] chapters;
            public ChapterMonster[] monsters;
        }

        private static Catalog catalog;
        public string territoryId, chapterName, displayNumber, previewImage, previewTint, bossId;
        public string[] previewMonsterIcons;
        public string[] previewMonsterIds;
        public int territoryDifficulty = 1;
        public BattleLevelType[] levels;
        public ChapterEncounter[] stages;
        public V4GoldRewards goldRewards;

        public static IReadOnlyList<BattleProgression> Chapters
        {
            get
            {
                if (catalog != null) return catalog.chapters;
                TextAsset asset = Resources.Load<TextAsset>("Gameplay/V4BattleProgression");
                var loaded = asset == null ? null : JsonUtility.FromJson<Catalog>(asset.text);
                if (loaded?.chapters?.Length != 5 || loaded.monsters == null)
                    throw new InvalidOperationException("Invalid V4 chapter catalogue.");
                foreach (var chapter in loaded.chapters)
                {
                    if (string.IsNullOrEmpty(chapter.territoryId) || chapter.levels?.Length != 5 ||
                        chapter.levels[4] != BattleLevelType.Boss || chapter.stages?.Length != 5)
                        throw new InvalidOperationException("Invalid V4 chapter progression.");
                }
                catalog = loaded;
                return catalog.chapters;
            }
        }

        public static BattleLevel ForLevel(int levelId) => ContinuousLevels.Create(levelId);

        public static BattleProgression Load() => Chapters[0];

        internal static BattleProgression Find(string id)
        {
            foreach (var chapter in Chapters)
                if (chapter.territoryId == id) return chapter;
            return null;
        }

        internal static ChapterMonster Monster(string id) =>
            Array.Find(catalog.monsters, monster => monster.id == id) ??
                throw new InvalidOperationException($"Missing chapter monster {id}.");

        public bool IsUnlocked(V4CardCollection wallet)
        {
            var chapters = Chapters;
            for (int i = 0; i < chapters.Count; i++)
                if (chapters[i] == this)
                    return i == 0 || wallet?.HasClearedTerritory(chapters[i - 1].territoryId) == true;
            return false;
        }

        public string UnlockCondition
        {
            get
            {
                int index = Array.IndexOf(catalog.chapters, this);
                return index <= 0 ? string.Empty : GameText.Format("锁定 · 通关 {0}-5 解锁", index);
            }
        }

        public string FirstClearFeedback()
        {
            var chapters = Chapters;
            int index = Array.IndexOf(catalog.chapters, this);
            return index == chapters.Count - 1 ? GameText.Tr("无尽模式已解锁")
                : GameText.Format("已解锁{0} · {1}", GameText.Tr(chapters[index + 1].displayNumber), GameText.Tr(chapters[index + 1].chapterName));
        }

        public BattleLevel LevelAt(int number) => new BattleLevel(number, levels[number - 1], stages[number - 1]);
    }
}
