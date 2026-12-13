using System;
using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>
    /// Runtime safety thresholds for a marble that has stopped making physical progress.
    /// These values only affect a suspected stall; normal launches retain their existing physics.
    /// </summary>
    [Serializable]
    public sealed class MarbleRecoverySettings
    {
        [SerializeField] private float stalledSpeedThreshold = 0.40f;
        [SerializeField] private float progressDistanceThreshold = 0.018f;
        [SerializeField] private float escapeAttemptDelay = 1.0f;
        [SerializeField] private float settleAfterEscapeDelay = 0.65f;
        [SerializeField] private float escapeImpulse = 1.35f;

        public MarbleRecoverySettings() { }

        public MarbleRecoverySettings(float stalledSpeed, float progressDistance, float escapeDelay, float settleDelay, float impulse)
        {
            stalledSpeedThreshold = stalledSpeed;
            progressDistanceThreshold = progressDistance;
            escapeAttemptDelay = escapeDelay;
            settleAfterEscapeDelay = settleDelay;
            escapeImpulse = impulse;
        }

        public float StalledSpeedThreshold => Mathf.Max(0.01f, stalledSpeedThreshold);
        public float ProgressDistanceThreshold => Mathf.Max(0.001f, progressDistanceThreshold);
        public float EscapeAttemptDelay => Mathf.Max(0.1f, escapeAttemptDelay);
        public float SettleAfterEscapeDelay => Mathf.Max(0.1f, settleAfterEscapeDelay);
        public float EscapeImpulse => Mathf.Max(0.01f, escapeImpulse);
    }
}
