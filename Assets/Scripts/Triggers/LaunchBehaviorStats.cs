using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class LaunchBehaviorStats
    {
        private const int HistoryCapacity = 20;
        private readonly Queue<LaunchRecord> _recentLaunches = new Queue<LaunchRecord>(HistoryCapacity);
        private readonly Dictionary<string, int> _slotHits = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _slotSpecialTriggers = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _marbleLaunches = new Dictionary<string, int>();
        private readonly Dictionary<string, Dictionary<string, int>> _marbleSlotHits = new Dictionary<string, Dictionary<string, int>>();

        public int CompletedLaunches { get; private set; }

        public void Reset()
        {
            _recentLaunches.Clear();
            _slotHits.Clear();
            _slotSpecialTriggers.Clear();
            _marbleLaunches.Clear();
            _marbleSlotHits.Clear();
            CompletedLaunches = 0;
        }

        public void RecordLaunch(string marbleId, float chargePercent, float launchAngle = 0f)
        {
            if (string.IsNullOrEmpty(marbleId)) return;
            if (_recentLaunches.Count == HistoryCapacity) _recentLaunches.Dequeue();
            _recentLaunches.Enqueue(new LaunchRecord(marbleId, Mathf.Clamp01(chargePercent), launchAngle));
            _marbleLaunches.TryGetValue(marbleId, out int launches);
            _marbleLaunches[marbleId] = launches + 1;
            CompletedLaunches++;
        }

        public void RecordBumperHit(string marbleId, string slotId)
        {
            if (string.IsNullOrEmpty(slotId)) return;
            _slotHits.TryGetValue(slotId, out int totalHits);
            _slotHits[slotId] = totalHits + 1;
            if (string.IsNullOrEmpty(marbleId)) return;
            if (!_marbleSlotHits.TryGetValue(marbleId, out Dictionary<string, int> hits))
            {
                hits = new Dictionary<string, int>();
                _marbleSlotHits.Add(marbleId, hits);
            }
            hits.TryGetValue(slotId, out int marbleHits);
            hits[slotId] = marbleHits + 1;
        }

        public void RecordSpecialTrigger(string slotId)
        {
            if (string.IsNullOrEmpty(slotId)) return;
            _slotSpecialTriggers.TryGetValue(slotId, out int count);
            _slotSpecialTriggers[slotId] = count + 1;
        }

        public float GetSlotHeat(string slotId, float baselineHeat)
        {
            _slotHits.TryGetValue(slotId, out int hits);
            float observedHeat = hits / Mathf.Max(1f, CompletedLaunches);
            float observationWeight = Mathf.Clamp01(CompletedLaunches / 20f);
            return Mathf.Lerp(Mathf.Max(0.01f, baselineHeat), Mathf.Max(0.01f, observedHeat), observationWeight);
        }

        public float GetEquippedSlotHeat(string slotId, IReadOnlyList<string> equippedMarbleIds, float baselineHeat)
        {
            if (equippedMarbleIds == null || equippedMarbleIds.Count == 0) return GetSlotHeat(slotId, baselineHeat);
            float weightedHits = 0f;
            float weightedLaunches = 0f;
            foreach (string marbleId in equippedMarbleIds)
            {
                if (string.IsNullOrEmpty(marbleId)) continue;
                _marbleLaunches.TryGetValue(marbleId, out int launches);
                if (launches <= 0) continue;
                int hits = 0;
                if (_marbleSlotHits.TryGetValue(marbleId, out Dictionary<string, int> bySlot)) bySlot.TryGetValue(slotId, out hits);
                weightedHits += hits;
                weightedLaunches += launches;
            }
            if (weightedLaunches <= 0f) return GetSlotHeat(slotId, baselineHeat);
            float observedHeat = weightedHits / weightedLaunches;
            float observationWeight = Mathf.Clamp01(weightedLaunches / 12f);
            return Mathf.Lerp(Mathf.Max(0.01f, baselineHeat), Mathf.Max(0.01f, observedHeat), observationWeight);
        }

        public float GetMarbleUsage(string marbleId)
        {
            if (string.IsNullOrEmpty(marbleId) || CompletedLaunches <= 0) return 0f;
            _marbleLaunches.TryGetValue(marbleId, out int launches);
            return launches / (float)CompletedLaunches;
        }

        public int GetSpecialTriggerCount(string slotId)
        {
            _slotSpecialTriggers.TryGetValue(slotId, out int count);
            return count;
        }

        [Serializable]
        private readonly struct LaunchRecord
        {
            public LaunchRecord(string marbleId, float chargePercent, float launchAngle)
            {
                MarbleId = marbleId;
                ChargePercent = chargePercent;
                LaunchAngle = launchAngle;
            }

            public string MarbleId { get; }
            public float ChargePercent { get; }
            public float LaunchAngle { get; }
        }
    }
}
