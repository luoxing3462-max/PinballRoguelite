using System;
using UnityEngine;

namespace PinballRoguelite
{
    // The existing progression catalogue still owns the five themes, monster definitions and payouts.
    [Serializable]
    internal sealed class ContinuousLevels
    {
        [Serializable]
        internal sealed class Band
        {
            public int through, minPegs, maxPegs, minEnemies, maxEnemies;
            public string theme;
        }

        public int generatorVersion, seedSalt, minPegDistancePixels, selectionAttempts;
        public Band[] bands;
        public int[] eliteLevels, bossLevels;
        // Keep the cadence out of the V1 layout fingerprint so ordinary levels retain their seeds.
        [Serializable]
        private sealed class BossSchedule
        {
            public int bossInterval;
        }
        private BossSchedule schedule;
        private static ContinuousLevels config;
        private int fingerprint;

        internal static BattleLevel Create(int id)
        {
            if (id < 1) throw new ArgumentOutOfRangeException(nameof(id));
            if (config == null)
            {
                var asset = Resources.Load<TextAsset>("Gameplay/ContinuousLevels");
                try
                {
                    if (asset != null)
                    {
                        config = JsonUtility.FromJson<ContinuousLevels>(asset.text);
                        if (config != null) config.schedule = JsonUtility.FromJson<BossSchedule>(asset.text);
                    }
                }
                catch (ArgumentException error)
                {
                    Debug.LogWarning($"[Level {id}] {error.Message}");
                }
                if (config == null)
                {
                    Debug.LogWarning($"[Level {id}] Missing or invalid ContinuousLevels. Using V1 safe defaults.");
                    return SafeLevel(id);
                }
                // Stable across processes and line endings. Do not use string.GetHashCode or UnityEngine.Random.
                int hash = config.seedSalt;
                foreach (char c in JsonUtility.ToJson(config)) hash = unchecked(hash * 31 + c);
                config.fingerprint = hash;
            }
            if (config.bands == null || config.bands.Length == 0 || config.generatorVersion < 1)
            {
                Debug.LogWarning($"[Level {id}] Missing generation bands or version. Using V1 safe defaults.");
                return SafeLevel(id);
            }
            return config.Resolve(id);
        }

        // Independent of the editable parameters. The same V1 seed and roster are exercised in Play Mode.
        internal static BattleLevel SafeLevel(int id) => CreateFallback(id, null);

        internal static BattleLevel SafeBoard(BattleLevel level) =>
            CreateFallback(level.LevelId, level.IsBossBattle ? level.Theme : null);

        private static BattleLevel CreateFallback(int id, BattleProgression bossTheme)
        {
            var encounter = new ChapterEncounter
            {
                bossId = bossTheme?.bossId,
                normalMin = 2, normalMax = 2, normalPool = new[] { "mushroom", "stone-bug" }
            };
            return new BattleLevel(id, bossTheme == null ? BattleLevelType.Normal : BattleLevelType.Boss, encounter)
            {
                Theme = bossTheme ?? BattleProgression.Load(), LayoutSeed = 492885531, GeneratorVersion = 1,
                PegCount = 8, MinimumSpacing = 80, Attempts = 1, RewardTier = bossTheme == null ? 1 : 5
            };
        }

        private BattleLevel Resolve(int id)
        {
            Band band = Array.Find(bands, item => item != null && id <= item.through) ?? bands[bands.Length - 1];
            BattleProgression theme = BattleProgression.Find(band?.theme);
            if (theme == null || band.minEnemies < 1 || band.minEnemies > band.maxEnemies ||
                band.minPegs < 0 || band.minPegs > band.maxPegs || selectionAttempts < 1)
            {
                Debug.LogWarning($"[Level {id}] Invalid theme, range or attempts. Using V1 safe defaults.");
                return SafeLevel(id);
            }
            int interval = schedule?.bossInterval ?? 0;
            bool boss = (interval > 0 && id % interval == 0) ||
                        (bossLevels != null && Array.IndexOf(bossLevels, id) >= 0);
            bool elite = !boss && eliteLevels != null && Array.IndexOf(eliteLevels, id) >= 0;
            int seed = unchecked(fingerprint ^ (id * 16777619) ^ (generatorVersion * 486187739));
            var rng = new System.Random(seed ^ 0x391E);
            // Cap requests before allocating the roster. Only the original free sockets can be used.
            int min = Mathf.Clamp(band.minEnemies, 1, 8);
            int count = rng.Next(min, Mathf.Clamp(band.maxEnemies, min, 8) + 1);
            string[] pool = theme.stages[3].normalPool;
            var lineup = new string[count];
            for (int i = 0; i < count; i++) lineup[i] = pool[rng.Next(pool.Length)];
            var encounter = new ChapterEncounter
            {
                normalPool = lineup, normalMin = count, normalMax = count,
                elitePool = theme.stages[2].elitePool, eliteMin = elite ? 1 : 0, eliteMax = elite ? 1 : 0,
                bossId = boss ? theme.bossId : null
            };
            int low = Mathf.Clamp(band.minPegs, 0, 43);
            int pegs = rng.Next(low, Mathf.Clamp(band.maxPegs, low, 43) + 1);
            var type = boss ? BattleLevelType.Boss : elite ? BattleLevelType.Elite : BattleLevelType.Normal;
            return new BattleLevel(id, type, encounter)
            {
                Theme = theme, LayoutSeed = seed, GeneratorVersion = generatorVersion,
                PegCount = pegs, MinimumSpacing = Mathf.Max(60, minPegDistancePixels),
                Attempts = Mathf.Clamp(selectionAttempts, 1, 32),
                RewardTier = boss ? 5 : 1 + (id - 1) % 5
            };
        }
    }
}
