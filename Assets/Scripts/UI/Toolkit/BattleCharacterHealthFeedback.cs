using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    /// <summary>
    /// Presents actual HP changes above a combatant.  This intentionally has its own UI layer
    /// from board collision feedback: bumper numbers stay attached to the bumper while HP
    /// changes stay attached to the player or enemy portrait position.
    /// </summary>
    public sealed class BattleCharacterHealthFeedback
    {
        private const float LifetimeSeconds = .8f;
        private const float PopupWidth = 116f;
        private const float PopupHeight = 58f;
        private static readonly Vector2 PlayerHeadCenter = new Vector2(118.5f, 184f);
        private static readonly Vector2 EnemyHeadCenter = new Vector2(611.5f, 136f);

        private readonly VisualElement layer;
        private readonly Font font;
        private readonly List<PopupState> pool = new List<PopupState>();
        private readonly List<PopupState> active = new List<PopupState>();
        private int sequence;

        public BattleCharacterHealthFeedback(VisualElement layer, Font font)
        {
            this.layer = layer;
            this.font = font;
        }

        public void ShowPlayerChange(int actualDelta) => Show(actualDelta, PlayerHeadCenter);
        public void ShowEnemyChange(int actualDelta) => Show(actualDelta, EnemyHeadCenter);

        public void Clear()
        {
            for (int index = active.Count - 1; index >= 0; index--)
                Recycle(active[index]);
            active.Clear();
        }

        private void Show(int actualDelta, Vector2 headCenter)
        {
            if (layer == null || actualDelta == 0) return;

            PopupState popup = GetPopup();
            string value = actualDelta > 0 ? $"+{actualDelta}" : actualDelta.ToString();
            Color color = actualDelta > 0 ? GamePalette.Hex("4BCB79") : GamePalette.Hex("F05265");
            popup.Outline.text = value;
            popup.Foreground.text = value;
            popup.Foreground.style.color = color;
            popup.Anchor = GetAnchor(headCenter, sequence++);
            popup.StartedAt = Time.unscaledTime;
            popup.Root.style.display = DisplayStyle.Flex;
            popup.Root.style.opacity = 1f;
            popup.Root.style.scale = new Scale(new Vector3(.7f, .7f, 1f));
            popup.Root.style.rotate = new Rotate(new Angle(0f, AngleUnit.Degree));
            active.Add(popup);
            Schedule(popup);
        }

        private PopupState GetPopup()
        {
            for (int index = 0; index < pool.Count; index++)
            {
                if (!pool[index].InUse)
                {
                    pool[index].InUse = true;
                    return pool[index];
                }
            }

            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.AddToClassList("character-health-popup");
            var outline = new Label { pickingMode = PickingMode.Ignore };
            outline.AddToClassList("character-health-popup-outline");
            var foreground = new Label { pickingMode = PickingMode.Ignore };
            foreground.AddToClassList("character-health-popup-foreground");
            if (font != null)
            {
                outline.style.unityFont = font;
                foreground.style.unityFont = font;
            }
            root.Add(outline);
            root.Add(foreground);
            layer.Add(root);
            var popup = new PopupState(root, outline, foreground) { InUse = true };
            pool.Add(popup);
            return popup;
        }

        private void Schedule(PopupState popup)
        {
            popup.ScheduledItem?.Pause();
            popup.ScheduledItem = popup.Root.schedule.Execute(() => Animate(popup)).Every(16);
        }

        private void Animate(PopupState popup)
        {
            if (!popup.InUse) return;

            float progress = Mathf.Clamp01((Time.unscaledTime - popup.StartedAt) / LifetimeSeconds);
            float jump = progress < .15f ? -10f * EaseOutCubic(progress / .15f) : -10f;
            float scale = EvaluateScale(progress);
            float wobble = EvaluateWobble(progress);
            float opacity = progress < .3f ? 1f : 1f - EaseOutCubic((progress - .3f) / .5f);

            popup.Root.style.left = popup.Anchor.x + wobble;
            popup.Root.style.top = popup.Anchor.y + jump;
            popup.Root.style.scale = new Scale(new Vector3(scale, scale, 1f));
            popup.Root.style.opacity = opacity;

            if (progress < 1f) return;
            active.Remove(popup);
            Recycle(popup);
        }

        private static Vector2 GetAnchor(Vector2 headCenter, int index)
        {
            // Keep rapid consecutive events readable without displacing their source identity.
            float horizontalOffset = (index % 3 - 1) * 10f;
            float verticalOffset = (index % 2) * -8f;
            return new Vector2(
                Mathf.Clamp(headCenter.x - PopupWidth * .5f + horizontalOffset, 0f, 750f - PopupWidth),
                Mathf.Clamp(headCenter.y - PopupHeight * .5f + verticalOffset, 0f, 425f - PopupHeight));
        }

        private void Recycle(PopupState popup)
        {
            popup.ScheduledItem?.Pause();
            popup.ScheduledItem = null;
            popup.InUse = false;
            popup.Root.style.display = DisplayStyle.None;
        }

        private static float EvaluateScale(float progress)
        {
            if (progress < .15f)
                return Mathf.Lerp(.7f, 1.2f, EaseOutCubic(progress / .15f));
            if (progress < .3f)
                return Mathf.Lerp(1.2f, 1f, EaseOutCubic((progress - .15f) / .15f));
            return 1f;
        }

        private static float EvaluateWobble(float progress)
        {
            if (progress < .15f || progress > .3f) return 0f;
            float localProgress = (progress - .15f) / .15f;
            return Mathf.Sin(localProgress * Mathf.PI * 5f) * 3f * (1f - localProgress);
        }

        private static float EaseOutCubic(float value)
        {
            value = Mathf.Clamp01(value);
            return 1f - Mathf.Pow(1f - value, 3f);
        }

        private sealed class PopupState
        {
            public PopupState(VisualElement root, Label outline, Label foreground)
            {
                Root = root;
                Outline = outline;
                Foreground = foreground;
            }

            public VisualElement Root { get; }
            public Label Outline { get; }
            public Label Foreground { get; }
            public IVisualElementScheduledItem ScheduledItem { get; set; }
            public Vector2 Anchor { get; set; }
            public float StartedAt { get; set; }
            public bool InUse { get; set; }
        }
    }
}
