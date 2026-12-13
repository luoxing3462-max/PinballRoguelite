using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D), typeof(CapsuleCollider2D), typeof(HingeJoint2D))]
    public sealed class AutoFlipper2D : MonoBehaviour
    {
        private enum Phase { Ready, Rising, Holding, Returning, Cooling }

        [SerializeField] private BoxCollider2D detectionTrigger;
        [SerializeField] private bool pointsRight = true;
        [SerializeField, Range(1f, 45f)] private float liftAngle = 30f;
        [SerializeField, Min(.02f)] private float riseTime = .08f;
        [SerializeField, Min(0f)] private float holdTime = .06f;
        [SerializeField, Min(.02f)] private float returnTime = .18f;
        [SerializeField, Min(0f)] private float cooldown = .25f;
        [SerializeField, Min(0f)] private float minFallSpeed = .3f;
        [SerializeField, Min(1f)] private float motorTorque = 300f;

        private readonly List<Collider2D> overlaps = new List<Collider2D>(40);
        private readonly HashSet<Collider2D> usedContacts = new HashSet<Collider2D>();
        private System.Predicate<Collider2D> hasLeftSensor;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly HashSet<Rigidbody2D> liftedMarbles = new HashSet<Rigidbody2D>();
#endif
        private Rigidbody2D body;
        private CapsuleCollider2D paddle;
        private HingeJoint2D hinge;
        private Phase phase;
        private float phaseTime;
        private float idleAngle;
        private float targetLift;
        private int physicalLaunches;

        public string CurrentState => phase.ToString();
        public int StrokeCount { get; private set; }
        public int PhysicalLaunchCount => physicalLaunches;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            paddle = GetComponent<CapsuleCollider2D>();
            hinge = GetComponent<HingeJoint2D>();
            idleAngle = body.rotation;
            hasLeftSensor = HasLeftSensor;
            hinge.autoConfigureConnectedAnchor = false;
            hinge.connectedAnchor = body.position;
            hinge.useMotor = true;
            hinge.useLimits = true;
            ConfigureLimits();
        }

        private void ConfigureLimits()
        {
            // The joint's positive angle points clockwise relative to body rotation.
            const float tolerance = 1f;
            float idleJointAngle = hinge.jointAngle;
            float liftedJointAngle = idleJointAngle + (pointsRight ? -liftAngle : liftAngle);
            hinge.limits = new JointAngleLimits2D
            {
                min = Mathf.Min(idleJointAngle, liftedJointAngle) - tolerance,
                max = Mathf.Max(idleJointAngle, liftedJointAngle) + tolerance
            };
        }

        private void FixedUpdate()
        {
            float step = Time.fixedDeltaTime;
            usedContacts.RemoveWhere(hasLeftSensor);

            if (phase == Phase.Ready && TryFindFallingMarble(out Collider2D falling))
            {
                usedContacts.Add(falling);
                targetLift = pointsRight ? liftAngle : -liftAngle;
                StrokeCount++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                liftedMarbles.Clear();
#endif
                ChangePhase(Phase.Rising);
            }

            phaseTime += step;
            float angle = idleAngle;
            switch (phase)
            {
                case Phase.Rising:
                    angle += targetLift * Mathf.Clamp01(phaseTime / riseTime);
                    if (phaseTime >= riseTime) ChangePhase(Phase.Holding);
                    break;
                case Phase.Holding:
                    angle += targetLift;
                    if (phaseTime >= holdTime) ChangePhase(Phase.Returning);
                    break;
                case Phase.Returning:
                    angle += targetLift * (1f - Mathf.Clamp01(phaseTime / returnTime));
                    if (phaseTime >= returnTime) ChangePhase(Phase.Cooling);
                    break;
                case Phase.Cooling:
                    if (phaseTime >= cooldown) ChangePhase(Phase.Ready);
                    break;
            }

            var motor = hinge.motor;
            motor.maxMotorTorque = motorTorque;
            // A world-anchored hinge reports motor speed relative to the attached body.
            float speed = Mathf.DeltaAngle(angle, body.rotation) / step;
            float speedLimit = liftAngle / Mathf.Min(riseTime, returnTime);
            motor.motorSpeed = Mathf.Clamp(speed, -speedLimit, speedLimit);
            hinge.motor = motor;
        }

        private bool TryFindFallingMarble(out Collider2D falling)
        {
            falling = null;
            if (detectionTrigger == null) return false;

            var filter = new ContactFilter2D { useTriggers = false };
            detectionTrigger.Overlap(filter, overlaps);
            Transform rest = detectionTrigger.transform;
            float halfSpan = paddle.size.x * .5f;
            float surface = paddle.size.y * .5f;
            float earliest = riseTime + Time.fixedDeltaTime;
            foreach (Collider2D overlap in overlaps)
            {
                if (usedContacts.Contains(overlap) || !overlap.TryGetComponent(out V4MarbleState marble)
                    || !marble.CanInteractWithBoard) continue;
                Rigidbody2D marbleBody = overlap.attachedRigidbody;
                if (marbleBody == null || marbleBody.linearVelocity.y >= -minFallSpeed) continue;

                Vector2 position = rest.InverseTransformPoint(overlap.bounds.center);
                Vector2 velocity = rest.InverseTransformVector(marbleBody.linearVelocity);
                if (velocity.y >= 0f || position.y < surface) continue;

                float gap = Mathf.Max(0f, position.y - surface - overlap.bounds.extents.y);
                float contactTime = gap / -velocity.y;
                float contactX = position.x + velocity.x * contactTime;
                if (contactTime > earliest || Mathf.Abs(contactX - paddle.offset.x) > halfSpan) continue;
                earliest = contactTime;
                falling = overlap;
            }
            return falling != null;
        }

        private bool HasLeftSensor(Collider2D marble)
        {
            return marble == null || !marble.isActiveAndEnabled || !marble.attachedRigidbody.simulated ||
                !detectionTrigger.Distance(marble).isOverlapped;
        }

        private void ChangePhase(Phase next)
        {
            phase = next;
            phaseTime = 0f;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OnCollisionEnter2D(Collision2D collision) => RecordLaunch(collision);
        private void OnCollisionStay2D(Collision2D collision) => RecordLaunch(collision);

        private void RecordLaunch(Collision2D collision)
        {
            if (phase != Phase.Rising && phase != Phase.Holding) return;
            Rigidbody2D marbleBody = collision.rigidbody;
            if (marbleBody != null && marbleBody.linearVelocity.y > .5f &&
                marbleBody.TryGetComponent<V4MarbleState>(out _) && liftedMarbles.Add(marbleBody))
                physicalLaunches++;
        }

        private void OnDrawGizmosSelected()
        {
            if (!TryGetComponent(out CapsuleCollider2D capsule) || detectionTrigger == null) return;
            Transform rest = detectionTrigger.transform;
            Vector3 pivot = rest.position;
            Vector3 arm = rest.right * ((pointsRight ? 1f : -1f) * (capsule.size.x - capsule.size.y * .5f));
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(pivot, .04f);
            Gizmos.DrawLine(pivot, pivot + arm);
            Gizmos.color = Color.green;
            Gizmos.DrawLine(pivot, pivot + Quaternion.AngleAxis(pointsRight ? liftAngle : -liftAngle, Vector3.forward) * arm);
            Gizmos.matrix = rest.localToWorldMatrix;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(detectionTrigger.offset, detectionTrigger.size);
            Gizmos.matrix = Matrix4x4.identity;
#if UNITY_EDITOR
            UnityEditor.Handles.Label(pivot + Vector3.up * .35f,
                $"{phase}  {rest.eulerAngles.z:0.#}° / Δ{liftAngle:0.#}°  Hits: {physicalLaunches}");
#endif
        }
#endif
    }
}
