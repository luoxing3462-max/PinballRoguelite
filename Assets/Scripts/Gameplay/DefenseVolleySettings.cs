using System;
using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>Inspector-owned tuning for the playable tower-volley prototype.</summary>
    [Serializable]
    public sealed class DefenseVolleySettings
    {
        [SerializeField, Min(1)] private int enemyAHealth = 20;
        [SerializeField, Min(1)] private int enemyBHealth = 30;
        [SerializeField, Min(1)] private int enemyCHealth = 50;
        [SerializeField, Min(1)] private int projectileDamage = 1;
        [Header("Parallel Projectile Presentation")]
        // The curve is intentionally Inspector-owned: its X axis is projectile count and its
        // Y axis is the delay before launching the next projectile.
        [SerializeField] private AnimationCurve shotIntervalByProjectileCount = new AnimationCurve(new Keyframe(1f, 0.30f), new Keyframe(10f, 0.18f), new Keyframe(30f, 0.08f), new Keyframe(60f, 0.05f), new Keyframe(100f, 0.035f));
        [SerializeField, Min(0.01f)] private float projectileFlightSeconds = 0.50f;
        [SerializeField, Min(1)] private int maximumSimultaneousProjectiles = 10;
        [SerializeField, Min(0f)] private float projectileTargetSpreadPixels = 12f;
        [Header("Settlement Supplementary Volley")]
        [Tooltip("倍率槽补射相对实时炮击的发射间隔倍率。")]
        [SerializeField, Range(0.1f, 1f)] private float supplementaryIntervalMultiplier = 0.65f;
        [Tooltip("倍率槽补射允许的最大同屏弹药数量。")]
        [SerializeField, Min(1)] private int supplementaryMaximumSimultaneousProjectiles = 12;
        [Tooltip("炮击队列在此时间内没有发射或命中进展时，结束未完成炮击以恢复回合。")]
        [SerializeField, Min(0.25f)] private float settlementProgressTimeoutSeconds = 1.5f;
        [SerializeField, Min(1f)] private float settlementQueueTimeoutSeconds = 8f;

        public int[] CreateEnemyHealthValues() => new[] { enemyAHealth, enemyBHealth, enemyCHealth };
        public int ProjectileDamage => Mathf.Max(1, projectileDamage);
        public float ProjectileFlightSeconds => Mathf.Max(0.01f, projectileFlightSeconds);
        public int MaximumSimultaneousProjectiles => Mathf.Max(1, maximumSimultaneousProjectiles);
        public float ProjectileTargetSpreadPixels => Mathf.Max(0f, projectileTargetSpreadPixels);
        public float SupplementaryIntervalMultiplier => Mathf.Clamp(supplementaryIntervalMultiplier, 0.1f, 1f);
        public int SupplementaryMaximumSimultaneousProjectiles => Mathf.Max(MaximumSimultaneousProjectiles, supplementaryMaximumSimultaneousProjectiles);
        public float SettlementProgressTimeoutSeconds => Mathf.Max(0.25f, settlementProgressTimeoutSeconds);
        public float SettlementQueueTimeoutSeconds => Mathf.Max(1f, settlementQueueTimeoutSeconds);

        public float GetShotInterval(int projectileCount)
        {
            if (shotIntervalByProjectileCount == null || shotIntervalByProjectileCount.length == 0)
                return 0.10f;

            return Mathf.Max(0.01f, shotIntervalByProjectileCount.Evaluate(Mathf.Max(1, projectileCount)));
        }

        public float GetSupplementaryShotInterval(int projectileCount)
        {
            return Mathf.Max(0.01f, GetShotInterval(projectileCount) * SupplementaryIntervalMultiplier);
        }
    }
}
