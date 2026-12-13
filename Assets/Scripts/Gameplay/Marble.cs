using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public sealed class Marble : MonoBehaviour
    {
        public event Action<Marble, int> BumperHit;
        public event Action<Marble> SplitRequested;
        public event Action<Marble, float> Settled;

        public string Kind { get; private set; } = "normal";
        public MarbleDefinition Definition { get; private set; }
        public bool CanSplit { get; private set; }
        public bool IsActive { get; private set; } = true;
        public bool LastSettlementWasSpecial { get; private set; }
        public Vector2 LastBumperHitPosition { get; private set; }
        public Bumper2D LastBumperHit { get; private set; }
        public Rigidbody2D Body { get; private set; }

        internal float SettleBelowY { get; set; } = -6.2f;
        private const float MaximumLifetime = 14f;
        private const float MaximumBounciness = 0.82f;
        // Apply the requested additional 20% reduction to the already tuned rebound values.
        // Charge-to-impulse tuning is owned by LaunchPhysicsSettings.
        private const float BouncinessTuningMultiplier = 0.64f;
        private readonly HashSet<int> scoredBumpers = new HashSet<int>();
        private CircleCollider2D marbleCollider;
        private SpriteRenderer visual;
        // Runtime fallback circles can still use a marble-type tint. Imported launcher artwork
        // must remain at its authored colour after the marble has left the launcher.
        private bool usesAuthoredVisual;
        private bool splitUsed;
        private int bumperHitCount;
        private int remainingPierces;
        private float collisionAttackMultiplier = 1f;
        private Vector2 velocityBeforePhysicsStep;
        private float lifetime;
        private MarbleRecoverySettings recoverySettings = new MarbleRecoverySettings();
        private Vector2 lastProgressPosition;
        private static readonly ContactPoint2D[] RecoveryContacts = new ContactPoint2D[8];
        private float stalledTime;
        private Vector2 escapeOrigin;
        private bool escapeAttempted;
        private bool launcherGuideActive;
        private Vector2 launcherTurnCenter;
        private float launcherTurnRadius;
        private float launcherHandoffX;
        private float launcherGuideTime;
        [SerializeField, Min(1f)] private float maximumLinearSpeed = 48f;
        [SerializeField, Min(0.1f)] private float minimumLauncherGuideMultiplier = 0.75f;
        [SerializeField, Min(0.1f)] private float maximumLauncherGuideMultiplier = 1.40f;
        [SerializeField, Min(0.1f)] private float launcherGuideReferenceLaunchSpeed = 35f;
        private float launcherGuideMultiplier = 1f;

        private const float LauncherGuideForce = 26f;
        private const float LauncherRadialCorrection = 70f;
        private const float LauncherHandoffForce = 46f;
        private const float LauncherHandoffDelay = 0.55f;

        private void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Body.gravityScale = 1.1f;
            Body.mass = 1f;
            Body.linearDamping = 0.08f;
            Body.angularDamping = 0.2f;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            Body.interpolation = RigidbodyInterpolation2D.Interpolate;
            Body.sleepMode = RigidbodySleepMode2D.NeverSleep;

            marbleCollider = GetComponent<CircleCollider2D>();
            marbleCollider.radius = 0.19f;
            marbleCollider.sharedMaterial = new PhysicsMaterial2D("MarbleMaterial")
            {
                bounciness = 0.64f * BouncinessTuningMultiplier,
                friction = 0.04f
            };
            visual = GetComponentInChildren<SpriteRenderer>();
            if (visual == null)
                visual = SpriteFactory.AddVisual(transform, SpriteFactory.Circle, GamePalette.Cyan,
                    Vector2.one * 0.38f, 5);
        }

        public void Configure(string kind, Vector2 initialImpulse, bool canSplit, float childCollisionMultiplier = 1f)
        {
            Definition = MarbleCatalog.Get(kind);
            Kind = Definition.Id;
            CanSplit = canSplit && Definition.CanSplit;
            scoredBumpers.Clear();
            splitUsed = false;
            bumperHitCount = 0;
            remainingPierces = Definition.PierceNormalBumperCount;
            collisionAttackMultiplier = Mathf.Clamp01(childCollisionMultiplier);
            IsActive = true;
            IsReturningFromVortex = false;
            lifetime = 0f;
            lastProgressPosition = Body.position;
            stalledTime = 0f;
            escapeAttempted = false;
            LastSettlementWasSpecial = false;
            visual.color = usesAuthoredVisual ? Color.white : Definition.Color;
            Body.gravityScale = 1.1f * Definition.GravityScaleMultiplier;
            marbleCollider.sharedMaterial = new PhysicsMaterial2D("MarbleMaterial_" + Definition.Id)
            {
                bounciness = Mathf.Min(Definition.Bounciness * BouncinessTuningMultiplier, MaximumBounciness),
                friction = 0.04f
            };
            Body.linearVelocity = Vector2.zero;
            Body.angularVelocity = 0f;
            Body.AddForce(initialImpulse, ForceMode2D.Impulse);
            float launchStrength = Mathf.Clamp01(initialImpulse.magnitude / launcherGuideReferenceLaunchSpeed);
            launcherGuideMultiplier = Mathf.Lerp(minimumLauncherGuideMultiplier, maximumLauncherGuideMultiplier, launchStrength);
            gameObject.name = canSplit ? "SplitMarble" : "Marble";
        }

        public void ConfigureRecovery(MarbleRecoverySettings settings)
        {
            recoverySettings = settings ?? new MarbleRecoverySettings();
            lastProgressPosition = Body != null ? Body.position : transform.position;
            stalledTime = 0f;
            escapeAttempted = false;
        }

        /// <summary>
        /// Applies a battle-art marble sprite and keeps the physical circle exactly matched to
        /// its authored on-screen diameter. The caller supplies the board-space size derived
        /// from the PSD, so this does not depend on a texture's import pixels-per-unit setting.
        /// </summary>
        public void SetVisualSprite(Sprite sprite, Vector2 displaySize)
        {
            if (sprite == null || marbleCollider == null) return;
            if (visual == null)
                visual = SpriteFactory.AddVisual(transform, sprite, Color.white, displaySize, 5);

            visual.sprite = sprite;
            usesAuthoredVisual = true;
            visual.color = Color.white;
            visual.transform.localScale = new Vector3(displaySize.x / sprite.bounds.size.x, displaySize.y / sprite.bounds.size.y, 1f);
            marbleCollider.radius = Mathf.Min(displaySize.x, displaySize.y) * 0.5f;
        }

        /// <summary>
        /// Keeps a newly launched marble on the physical right-hand channel until it crosses
        /// into the playfield. This uses only force; the marble is never teleported or assigned
        /// a fixed velocity. Split children do not receive this guide because they already spawn
        /// inside the board.
        /// </summary>
        public void ConfigureLauncherGuide(Vector2 turnCenter, float turnRadius, float handoffX)
        {
            launcherGuideActive = true;
            launcherTurnCenter = turnCenter;
            launcherTurnRadius = Mathf.Max(0.1f, turnRadius);
            launcherHandoffX = handoffX;
            launcherGuideTime = 0f;
        }

        internal void CompleteLauncherHandoff(Vector2 exitVelocity)
        {
            launcherGuideActive = false;
            Body.linearVelocity = exitVelocity;
            ClampExcessLinearSpeed();
        }

        internal bool IsReturningFromVortex { get; private set; }

        internal void PauseForVortex()
        {
            IsReturningFromVortex = true;
            Body.linearVelocity = Vector2.zero;
            Body.angularVelocity = 0f;
            Body.simulated = false;
        }

        internal void RetireFromV4Board()
        {
            IsReturningFromVortex = false;
            Settle(1f);
        }

        internal void ResumeAfterVortex(Vector2 position, float dropSpeed)
        {
            Body.position = position;
            transform.position = new Vector3(position.x, position.y, transform.position.z);
            Body.angularVelocity = 0f;
            Body.simulated = true;
            CompleteLauncherHandoff(Vector2.down * dropSpeed);
            lastProgressPosition = position;
            stalledTime = 0f;
            escapeAttempted = false;
            lifetime = 0f;
            IsReturningFromVortex = false;
        }

        private void FixedUpdate()
        {
            if (!IsActive || !Body.simulated) return;
            ApplyLauncherGuide();
            ClampExcessLinearSpeed();
            velocityBeforePhysicsStep = Body.linearVelocity;
            lifetime += Time.fixedDeltaTime;
            if (transform.position.y < SettleBelowY || lifetime > MaximumLifetime)
            {
                Settle(1);
                return;
            }

            TrackStallRecovery();
        }

        private void TrackStallRecovery()
        {
            // A marble in the guided launch channel is still progressing through the authored
            // route. Recovery only belongs to a marble that has entered the playfield.
            if (launcherGuideActive) return;

            float progressDistance = recoverySettings.ProgressDistanceThreshold;
            float speedThreshold = recoverySettings.StalledSpeedThreshold;
            bool changedPosition = Vector2.Distance(Body.position, lastProgressPosition) >= progressDistance;
            bool hasMeaningfulSpeed = Body.linearVelocity.sqrMagnitude >= speedThreshold * speedThreshold;
            if (escapeAttempted)
            {
                // A marble that rolled away can recover again if it perches on another peg.
                float releaseDistance = Mathf.Max(.6f, marbleCollider.radius * 3f);
                if ((Body.position - escapeOrigin).sqrMagnitude >= releaseDistance * releaseDistance)
                    escapeAttempted = false;
            }

            if (changedPosition || hasMeaningfulSpeed)
            {
                lastProgressPosition = Body.position;
                stalledTime = 0f;
                return;
            }

            stalledTime += Time.fixedDeltaTime;
            if (!escapeAttempted && stalledTime >= recoverySettings.EscapeAttemptDelay)
            {
                escapeAttempted = true;
                stalledTime = 0f;
                escapeOrigin = Body.position;
                Body.AddForce(GetStallEscapeDirection() * recoverySettings.EscapeImpulse, ForceMode2D.Impulse);
                Debug.LogWarning($"Marble '{name}' stalled; applied one recovery impulse.", this);
                return;
            }

            if (escapeAttempted && stalledTime >= recoverySettings.SettleAfterEscapeDelay)
            {
                Debug.LogWarning($"Marble '{name}' remained stalled after recovery; settling safely.", this);
                Settle(1f);
            }
        }

        private Vector2 GetStallEscapeDirection()
        {
            Vector2 position = Body.position;
            int count = marbleCollider.GetContacts(RecoveryContacts);
            for (int i = 0; i < count; i++)
            {
                Vector2 fromContact = position - RecoveryContacts[i].point;
                if (fromContact.y <= marbleCollider.radius * .5f) continue;
                // Move off the support instead of falling back onto the same flat tip.
                float side = Mathf.Abs(fromContact.x) > .01f
                    ? Mathf.Sign(fromContact.x)
                    : position.x > 0f ? -1f : 1f;
                return new Vector2(side, .2f).normalized;
            }

            Vector2 velocity = Body.linearVelocity;
            return velocity.sqrMagnitude > .0001f ? velocity.normalized : Vector2.up;
        }

        private void ApplyLauncherGuide()
        {
            if (!launcherGuideActive) return;

            Vector2 position = Body.position;
            launcherGuideTime += Time.fixedDeltaTime;
            if (position.x <= launcherHandoffX && position.y >= launcherTurnCenter.y)
            {
                launcherGuideActive = false;
                return;
            }

            if (position.y < launcherTurnCenter.y)
            {
                Body.AddForce(Vector2.up * LauncherGuideForce * launcherGuideMultiplier, ForceMode2D.Force);
                ApplyLauncherHandoffForce(position);
                return;
            }

            Vector2 radial = position - launcherTurnCenter;
            if (radial.sqrMagnitude < 0.0001f) radial = Vector2.right;
            float currentRadius = radial.magnitude;
            Vector2 normal = radial / currentRadius;
            Vector2 counterClockwiseTangent = new Vector2(-normal.y, normal.x);
            float radialError = launcherTurnRadius - currentRadius;
            Body.AddForce(counterClockwiseTangent * LauncherGuideForce * launcherGuideMultiplier
                + normal * (radialError * LauncherRadialCorrection),
                ForceMode2D.Force);

            // If a material or a very low launch force stalls at the arc's apex, continue using
            // force toward the genuine one-way entrance. This is still physical movement and is
            // deliberately restricted to the off-board launcher channel.
            ApplyLauncherHandoffForce(position);
        }

        private void ApplyLauncherHandoffForce(Vector2 position)
        {
            if (launcherGuideTime < LauncherHandoffDelay) return;
            Vector2 handoffTarget = new Vector2(launcherHandoffX - 0.20f, launcherTurnCenter.y + 0.25f);
            Vector2 toHandoff = handoffTarget - position;
            if (toHandoff.sqrMagnitude > 0.0001f)
                Body.AddForce(toHandoff.normalized * LauncherHandoffForce * launcherGuideMultiplier, ForceMode2D.Force);
        }

        private void ClampExcessLinearSpeed()
        {
            var velocity = Body.linearVelocity;
            if (velocity.sqrMagnitude <= maximumLinearSpeed * maximumLinearSpeed) return;
            Body.linearVelocity = velocity.normalized * maximumLinearSpeed;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!IsActive) return;
            var bumper = collision.collider.GetComponent<Bumper2D>();
            if (bumper == null) bumper = collision.otherCollider.GetComponent<Bumper2D>();
            if (bumper == null) return;

            if (!scoredBumpers.Add(bumper.GetInstanceID())) return;
            bumperHitCount++;
            LastBumperHitPosition = bumper.transform.position;
            LastBumperHit = bumper;
            lastProgressPosition = Body.position;
            stalledTime = 0f;
            BumperHit?.Invoke(this, bumper.Points);

            if (remainingPierces > 0 && !bumper.SplitTrigger)
            {
                remainingPierces--;
                Body.linearVelocity = velocityBeforePhysicsStep;
            }

        }

        public bool RequestSplit()
        {
            if (!CanSplit || splitUsed || !IsActive) return false;
            splitUsed = true;
            SplitRequested?.Invoke(this);
            return true;
        }

        public float GetCollisionAttackMultiplier()
        {
            return Definition.GetCollisionMultiplier(bumperHitCount, collisionAttackMultiplier);
        }

        public void Settle(float multiplier, bool specialExit = false)
        {
            if (!IsActive || IsReturningFromVortex) return;
            IsActive = false;
            marbleCollider.enabled = false;
            Body.simulated = false;
            visual.enabled = false;
            LastSettlementWasSpecial = specialExit;
            Settled?.Invoke(this, Mathf.Max(0f, multiplier));
            Destroy(gameObject, 0.05f);
        }

        public void ConsumeForSplit()
        {
            if (!IsActive) return;
            IsActive = false;
            marbleCollider.enabled = false;
            Body.simulated = false;
            visual.enabled = false;
            Destroy(gameObject, 0.02f);
        }
    }
}
