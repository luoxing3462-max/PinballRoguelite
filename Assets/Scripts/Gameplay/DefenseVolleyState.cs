using System;
using System.Collections.Generic;

namespace PinballRoguelite
{
    /// <summary>
    /// Pure state for the temporary tower-defense prototype.  It has no Unity-object ownership,
    /// so projectile targeting and health distribution can be validated independently of UI.
    /// </summary>
    public sealed class DefenseVolleyState
    {
        private readonly List<int> _maximumHealth = new List<int>();
        private readonly List<int> _currentHealth = new List<int>();

        public int EnemyCount => _currentHealth.Count;
        public int TotalMaximumHealth { get; private set; }
        public int TotalCurrentHealth { get; private set; }
        public bool AllDefeated => TotalCurrentHealth <= 0;

        public void Configure(IReadOnlyList<int> healthValues)
        {
            _maximumHealth.Clear();
            _currentHealth.Clear();
            TotalMaximumHealth = 0;
            TotalCurrentHealth = 0;
            if (healthValues == null) return;

            for (int index = 0; index < healthValues.Count; index++)
            {
                int health = Math.Max(1, healthValues[index]);
                _maximumHealth.Add(health);
                _currentHealth.Add(health);
                TotalMaximumHealth += health;
                TotalCurrentHealth += health;
            }
        }

        public int GetCurrentHealth(int index) => index >= 0 && index < _currentHealth.Count ? _currentHealth[index] : 0;
        public int GetMaximumHealth(int index) => index >= 0 && index < _maximumHealth.Count ? _maximumHealth[index] : 0;

        public int GetNextLivingEnemyIndex()
        {
            for (int index = 0; index < _currentHealth.Count; index++)
                if (_currentHealth[index] > 0)
                    return index;
            return -1;
        }

        public int ApplyProjectile(int damage, out int targetIndex, out bool defeatedTarget)
        {
            targetIndex = GetNextLivingEnemyIndex();
            defeatedTarget = false;
            if (targetIndex < 0 || damage <= 0) return 0;

            int before = _currentHealth[targetIndex];
            int applied = Math.Min(before, damage);
            _currentHealth[targetIndex] = before - applied;
            TotalCurrentHealth = Math.Max(0, TotalCurrentHealth - applied);
            defeatedTarget = _currentHealth[targetIndex] == 0;
            return applied;
        }
    }
}
