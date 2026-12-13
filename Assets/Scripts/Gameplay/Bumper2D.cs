using UnityEngine;

namespace PinballRoguelite
{
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class Bumper2D : MonoBehaviour
    {
        public int Points { get; private set; } = 10;
        public bool SplitTrigger { get; private set; }
        public string SlotId { get; private set; }
        public TriggerDefinition Trigger { get; private set; }
        // The authored peg is 40 px wide. A 0.32-unit radius restores the intended visual
        // weight in the board while keeping the CircleCollider2D and SpriteRenderer congruent.
        public const float Radius = 0.32f;
        private CircleCollider2D bumperCollider;
        private SpriteRenderer visual;
        private TextMesh triggerLabel;
        private Coroutine triggerFeedback;

        private void Awake()
        {
            bumperCollider = GetComponent<CircleCollider2D>();
            bumperCollider.radius = Radius;
            ApplyPhysicsMaterial(false);
            visual = GetComponentInChildren<SpriteRenderer>();
            if (visual == null)
                visual = SpriteFactory.AddVisual(transform, SpriteFactory.Circle, Color.white,
                    Vector2.one * (Radius * 2f), 2);
        }

        public void Configure(int points, bool splitTrigger, string slotId = null)
        {
            Points = points;
            SplitTrigger = splitTrigger;
            SlotId = slotId ?? string.Empty;
            Trigger = null;
            ApplyPhysicsMaterial(splitTrigger);
            if (visual == null) visual = GetComponentInChildren<SpriteRenderer>();
            if (visual != null) visual.color = Color.white;
            if (triggerLabel != null) triggerLabel.gameObject.SetActive(false);
            gameObject.name = string.IsNullOrEmpty(SlotId) ? "Bumper" : $"Bumper_{SlotId}";
        }

        public void InstallTrigger(TriggerDefinition definition, int level = 1, bool showTemporaryIcon = true)
        {
            Trigger = definition;
            if (definition == null || visual == null) return;
            visual.color = definition.FeedbackColor;
            if (showTemporaryIcon)
            {
                EnsureTriggerLabel();
                triggerLabel.text = level > 1 ? definition.TemporaryIconText + "\nLv." + level : definition.TemporaryIconText;
                triggerLabel.color = Color.white;
                triggerLabel.gameObject.SetActive(true);
            }
            else if (triggerLabel != null)
            {
                triggerLabel.gameObject.SetActive(false);
            }
        }

        public void PlayTriggerInstallFeedback() => PlayFeedback(1.25f, .22f);
        public void PlayTriggerHitFeedback() => PlayFeedback(1.18f, .14f);

        /// <summary>Changes only the renderer sprite; the CircleCollider2D remains untouched.</summary>
        public void SetVisualSprite(Sprite sprite)
        {
            if (sprite == null) return;
            if (visual == null) visual = GetComponentInChildren<SpriteRenderer>();
            if (visual == null)
                visual = SpriteFactory.AddVisual(transform, sprite, Color.white, Vector2.one * (Radius * 2f), 2);
            visual.sprite = sprite;
            visual.color = Color.white;
            if (sprite.bounds.size.x > 0f && sprite.bounds.size.y > 0f)
            {
                float uniformScale = (Radius * 2f) / sprite.bounds.size.x;
                visual.transform.localScale = new Vector3(uniformScale, uniformScale, 1f);
            }
            visual.transform.localPosition = Vector3.zero;
        }

        /// <summary>
        /// Updates renderer-only art at an authored size and offset. The parent keeps its
        /// existing CircleCollider2D, so special-bumper decoration never changes physics.
        /// </summary>
        public void SetVisualSprite(Sprite sprite, Vector2 displaySize, Vector3 localPosition)
        {
            if (sprite == null || displaySize.x <= 0f || displaySize.y <= 0f) return;
            if (visual == null) visual = GetComponentInChildren<SpriteRenderer>();
            if (visual == null)
                visual = SpriteFactory.AddVisual(transform, sprite, Color.white, displaySize, 2);

            visual.sprite = sprite;
            visual.color = Color.white;
            if (sprite.bounds.size.x > 0f && sprite.bounds.size.y > 0f)
            {
                visual.transform.localScale = new Vector3(displaySize.x / sprite.bounds.size.x,
                    displaySize.y / sprite.bounds.size.y, 1f);
            }
            visual.transform.localPosition = localPosition;
        }

        private void ApplyPhysicsMaterial(bool splitTrigger)
        {
            if (bumperCollider == null) bumperCollider = GetComponent<CircleCollider2D>();
            bumperCollider.sharedMaterial = new PhysicsMaterial2D(splitTrigger ? "SplitBumperMaterial" : "BumperMaterial")
            {
                bounciness = splitTrigger ? 0.91f : 0.82f,
                friction = splitTrigger ? 0.01f : 0.035f
            };
        }

        private void EnsureTriggerLabel()
        {
            if (triggerLabel != null) return;
            GameObject labelObject = new GameObject("TriggerIcon");
            labelObject.transform.SetParent(transform, false);
            labelObject.transform.localPosition = new Vector3(0f, 0f, -0.1f);
            triggerLabel = labelObject.AddComponent<TextMesh>();
            triggerLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            triggerLabel.alignment = TextAlignment.Center;
            triggerLabel.anchor = TextAnchor.MiddleCenter;
            triggerLabel.characterSize = .18f;
            triggerLabel.fontSize = 34;
            triggerLabel.GetComponent<MeshRenderer>().sortingOrder = 4;
        }

        private void PlayFeedback(float peakScale, float duration)
        {
            if (Trigger == null) return;
            if (triggerFeedback != null) StopCoroutine(triggerFeedback);
            triggerFeedback = StartCoroutine(AnimateFeedback(peakScale, duration));
        }

        private System.Collections.IEnumerator AnimateFeedback(float peakScale, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float pulse = Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI);
                float scale = Mathf.Lerp(1f, peakScale, pulse);
                transform.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }
            transform.localScale = Vector3.one;
            triggerFeedback = null;
        }
    }
}
