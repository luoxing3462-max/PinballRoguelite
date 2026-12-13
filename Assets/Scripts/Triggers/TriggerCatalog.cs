using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public static class TriggerCatalog
    {
        private static readonly Dictionary<TriggerId, TriggerDefinition> Definitions = new Dictionary<TriggerId, TriggerDefinition>();
        private static bool _loaded;
        private static TriggerTuning _tuning;

        public static TriggerTuning Tuning
        {
            get
            {
                EnsureLoaded();
                if (_tuning == null) throw new MissingReferenceException("Missing Resources/Triggers/TriggerTuning asset.");
                return _tuning;
            }
        }

        public static TriggerDefinition Get(TriggerId id)
        {
            EnsureLoaded();
            if (!Definitions.TryGetValue(id, out TriggerDefinition definition) || definition == null)
                throw new MissingReferenceException($"Missing trigger definition for {id}.");
            return definition;
        }

        public static List<TriggerDefinition> PickDistinct(int count, int seed)
        {
            EnsureLoaded();
            List<TriggerDefinition> pool = new List<TriggerDefinition>(Definitions.Values);
            List<TriggerDefinition> result = new List<TriggerDefinition>(count);
            System.Random random = new System.Random(seed);
            while (pool.Count > 0 && result.Count < count)
            {
                int index = random.Next(pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }
            return result;
        }

        public static List<TriggerDefinition> PickRewardDistinct(int count, int seed, IReadOnlyList<string> equippedMarbleIds,
            LaunchBehaviorStats behavior, Func<TriggerDefinition, bool> isEligible = null)
        {
            EnsureLoaded();
            List<TriggerDefinition> pool = new List<TriggerDefinition>();
            foreach (TriggerDefinition definition in Definitions.Values)
                if (definition != null && (isEligible == null || isEligible(definition)))
                    pool.Add(definition);
            List<TriggerDefinition> result = new List<TriggerDefinition>(count);
            System.Random random = new System.Random(seed);
            while (pool.Count > 0 && result.Count < count)
            {
                float totalWeight = 0f;
                List<float> weights = new List<float>(pool.Count);
                foreach (TriggerDefinition definition in pool)
                {
                    float weight = GetRewardWeight(definition.Id, equippedMarbleIds, behavior);
                    weights.Add(weight);
                    totalWeight += weight;
                }
                float roll = (float)random.NextDouble() * Mathf.Max(.01f, totalWeight);
                int selected = pool.Count - 1;
                for (int index = 0; index < weights.Count; index++)
                {
                    roll -= weights[index];
                    if (roll > 0f) continue;
                    selected = index;
                    break;
                }
                result.Add(pool[selected]);
                pool.RemoveAt(selected);
            }
            return result;
        }

        private static float GetRewardWeight(TriggerId triggerId, IReadOnlyList<string> equippedMarbleIds, LaunchBehaviorStats behavior)
        {
            if (equippedMarbleIds == null || equippedMarbleIds.Count == 0) return 1f;
            float total = 0f;
            foreach (string marbleId in equippedMarbleIds)
            {
                float usage = behavior != null ? behavior.GetMarbleUsage(marbleId) : 0f;
                total += Tuning.GetMarbleAffinity(marbleId, triggerId) * Mathf.Max(.35f, usage);
            }
            return Mathf.Max(.01f, total / equippedMarbleIds.Count);
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            foreach (TriggerDefinition definition in Resources.LoadAll<TriggerDefinition>("Triggers"))
                if (definition != null)
                    Definitions[definition.Id] = definition;
            _tuning = Resources.Load<TriggerTuning>("Triggers/TriggerTuning");
        }
    }
}
