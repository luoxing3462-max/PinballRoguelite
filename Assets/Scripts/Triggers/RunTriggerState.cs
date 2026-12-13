using System;
using System.Collections.Generic;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class InstalledTrigger
    {
        public InstalledTrigger(string slotId, TriggerId triggerId, int level = 1)
        {
            SlotId = slotId;
            TriggerId = triggerId;
            Level = Math.Max(1, level);
        }

        public string SlotId { get; private set; }
        public TriggerId TriggerId { get; }
        public int Level { get; private set; }

        public bool TryUpgrade(int maximumLevel)
        {
            if (Level >= maximumLevel) return false;
            Level++;
            return true;
        }

        public void MoveToSlot(string slotId)
        {
            if (!string.IsNullOrEmpty(slotId)) SlotId = slotId;
        }
    }

    [Serializable]
    public sealed class RunTriggerState
    {
        private readonly List<InstalledTrigger> _installed = new List<InstalledTrigger>();
        private TriggerId? _pendingCore;

        public IReadOnlyList<InstalledTrigger> Installed => _installed;

        public bool HasPendingCore => _pendingCore.HasValue;

        public void Reset()
        {
            _installed.Clear();
            _pendingCore = null;
        }

        public void SetPendingCore(TriggerId triggerId) => _pendingCore = triggerId;

        public bool TryConsumePendingCore(out TriggerId triggerId)
        {
            if (!_pendingCore.HasValue)
            {
                triggerId = default;
                return false;
            }
            triggerId = _pendingCore.Value;
            _pendingCore = null;
            return true;
        }

        public bool CanInstall(int maximumInstalledTriggers) => _installed.Count < maximumInstalledTriggers;

        public bool ContainsSlot(string slotId)
        {
            foreach (InstalledTrigger trigger in _installed)
                if (trigger.SlotId == slotId)
                    return true;
            return false;
        }

        public bool TryInstall(string slotId, TriggerId triggerId, int maximumInstalledTriggers)
        {
            if (string.IsNullOrEmpty(slotId) || ContainsSlot(slotId) || !CanInstall(maximumInstalledTriggers)) return false;
            _installed.Add(new InstalledTrigger(slotId, triggerId));
            return true;
        }

        public bool TryRelocate(InstalledTrigger installed, string slotId)
        {
            if (installed == null || string.IsNullOrEmpty(slotId) || ContainsSlot(slotId)) return false;
            installed.MoveToSlot(slotId);
            return true;
        }

        public int GetLevel(string slotId)
        {
            foreach (InstalledTrigger trigger in _installed)
                if (trigger.SlotId == slotId)
                    return trigger.Level;
            return 1;
        }

        public bool CanUpgrade(int maximumLevel)
        {
            foreach (InstalledTrigger trigger in _installed)
                if (trigger.Level < maximumLevel)
                    return true;
            return false;
        }

        public bool CanUpgrade(TriggerId triggerId, int maximumLevel)
        {
            foreach (InstalledTrigger trigger in _installed)
                if (trigger.TriggerId == triggerId && trigger.Level < maximumLevel)
                    return true;
            return false;
        }

        public bool TryUpgrade(TriggerId triggerId, int maximumLevel, out InstalledTrigger upgraded)
        {
            upgraded = null;
            foreach (InstalledTrigger trigger in _installed)
            {
                if (trigger.TriggerId != triggerId || trigger.Level >= maximumLevel) continue;
                if (upgraded == null || trigger.Level < upgraded.Level) upgraded = trigger;
            }
            return upgraded != null && upgraded.TryUpgrade(maximumLevel);
        }
    }
}
