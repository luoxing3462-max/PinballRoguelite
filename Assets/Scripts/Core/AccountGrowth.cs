using System;
using System.Linq;
using UnityEngine;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class GrowthNode
    {
        public string id, name, english, description, englishDescription;
        public int stage, maxRank, perRank;
        public bool core;
    }

    [Serializable]
    public sealed class AccountGrowth
    {
        public const int MaxLevel = 37;
        public const int SaveVersion = 1;
        public static int MaximumXp => XpAtLevel(MaxLevel);

        public int[] stageLevels;
        public GrowthNode[] nodes;
        public int normalKillXp, eliteKillXp, bossKillXp, normalWinXp, bossWinXp, defeatXp;
        public int baseAmmoCapacity, carryAmmo, tacticalCarryAmmo;
        public int criticalChance, criticalMultiplier, focusBonus;

        private static AccountGrowth config;
        public static AccountGrowth Config => config ??= Load();

        private static AccountGrowth Load()
        {
            var asset = Resources.Load<TextAsset>("Gameplay/AccountGrowth");
            var result = asset == null ? null : JsonUtility.FromJson<AccountGrowth>(asset.text);
            if (result?.stageLevels?.Length != 5 || result.nodes?.Length != 12 ||
                result.nodes.Any(node => node == null || node.stage < 1 || node.stage > 5 || node.maxRank < 1) ||
                result.nodes.Select(node => node.id).Distinct().Count() != 12 ||
                result.nodes.Sum(node => node.maxRank) != MaxLevel - 1)
                throw new InvalidOperationException("Invalid account growth configuration.");
            return result;
        }

        public static int XpToNext(int level)
        {
            if (level >= MaxLevel) return 0;
            int n = Math.Max(0, level - 1);
            return 25 + 4 * n + n * n / 4;
        }

        public static int XpAtLevel(int level)
        {
            int total = 0;
            for (int current = 1; current < Math.Min(level, MaxLevel); current++)
                total += XpToNext(current);
            return total;
        }

        public static int LevelForXp(int xp)
        {
            int level = 1;
            while (level < MaxLevel && xp >= XpToNext(level))
                xp -= XpToNext(level++);
            return level;
        }

        public GrowthNode Find(string id) => Array.Find(nodes, node => node.id == id);
        public int RequiredLevel(GrowthNode node) => stageLevels[node.stage - 1];

        internal int KillExperience(BattleLevelType kind) => Math.Max(0, kind == BattleLevelType.Boss
            ? bossKillXp : kind == BattleLevelType.Elite ? eliteKillXp : normalKillXp);

        internal static int ApplyPercent(int value, int percent) =>
            (int)Math.Min(int.MaxValue, ((long)Math.Max(0, value) * (100L + Math.Max(0, percent)) + 50L) / 100L);
    }
}
