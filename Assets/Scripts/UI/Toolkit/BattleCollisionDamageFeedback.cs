using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    /// <summary>
    /// Pooled, UI Toolkit-only collision-damage presentation. It receives board-art coordinates
    /// from BattleUIV2Controller, so gameplay physics and score calculation remain untouched.
    /// </summary>
    public sealed class BattleCollisionDamageFeedback
    {
        private const float LifetimeSeconds = 1f;
        private const float PopupWidth = 108f;
        private const float PopupHeight = 54f;

        private readonly VisualElement layer;
        private readonly Font font;
        private readonly bool compact;
        private readonly List<PopupState> pool = new List<PopupState>();
        private readonly List<PopupState> active = new List<PopupState>();

        public BattleCollisionDamageFeedback(VisualElement layer, Font font, bool compact = false)
        {
            this.layer = layer;
            this.font = font;
            this.compact = compact;
        }

        public void Show(int damage, Vector2 boardArtworkPosition)
        {
            if (layer == null || damage <= 0) return;
            ShowText(damage.ToString(), boardArtworkPosition, Color.white);
        }

        public void Show(int damage, Vector2 boardArtworkPosition, Color color)
        {
            if (layer == null || damage <= 0) return;
            ShowText(damage.ToString(), boardArtworkPosition, color);
        }

        private float Clock => compact ? Time.time : Time.unscaledTime;

        public void ShowText(string text, Vector2 boardArtworkPosition, Color color)
        {
            if (layer == null || string.IsNullOrEmpty(text)) return;

            var popup = GetPopup();
            popup.Label.text = text;
            popup.Label.style.color = color;
            popup.Anchor = GetCenteredAnchor(boardArtworkPosition);
            popup.StartedAt = Clock;
            popup.Label.style.display = DisplayStyle.Flex;
            popup.Label.style.opacity = 1f;
            popup.Label.style.scale = new Scale(new Vector3(.7f, .7f, 1f));
            popup.Label.style.rotate = new Rotate(new Angle(0f, AngleUnit.Degree));
            popup.Label.style.left = popup.Anchor.x;
            popup.Label.style.top = popup.Anchor.y;
            active.Add(popup);
            Schedule(popup);
        }

        public void Clear()
        {
            for (int index = active.Count - 1; index >= 0; index--)
                Recycle(active[index]);
            active.Clear();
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

            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(compact ? "v4-monster-damage-popup" : "collision-damage-popup");
            if (font != null) label.style.unityFont = font;
            layer.Add(label);
            var popup = new PopupState(label) { InUse = true };
            pool.Add(popup);
            return popup;
        }

        private void Schedule(PopupState popup)
        {
            popup.ScheduledItem?.Pause();
            popup.ScheduledItem = popup.Label.schedule.Execute(() => Animate(popup)).Every(16);
        }

        private void Animate(PopupState popup)
        {
            if (!popup.InUse) return;

            float progress = Mathf.Clamp01((Clock - popup.StartedAt) / (compact ? .32f : LifetimeSeconds));
            float scale = EvaluateScale(progress);
            float shakeAngle = compact ? 0f : EvaluateShakeAngle(progress);
            float opacity = 1f - SmoothStep(.75f, 1f, progress);

            popup.Label.style.scale = new Scale(new Vector3(scale, scale, 1f));
            popup.Label.style.rotate = new Rotate(new Angle(shakeAngle, AngleUnit.Degree));
            popup.Label.style.left = popup.Anchor.x;
            popup.Label.style.top = popup.Anchor.y;
            popup.Label.style.opacity = opacity;

            if (progress < 1f) return;
            active.Remove(popup);
            Recycle(popup);
        }

        private Vector2 GetCenteredAnchor(Vector2 boardArtworkPosition)
        {
            if (compact)
                return new Vector2(
                    Mathf.Clamp(boardArtworkPosition.x - 32f, 0f, Mathf.Max(0f, layer.contentRect.width - 64f)),
                    Mathf.Clamp(boardArtworkPosition.y - 17f, 0f, Mathf.Max(0f, layer.contentRect.height - 34f)));
            return ClampAnchor(boardArtworkPosition - new Vector2(PopupWidth * .5f, PopupHeight * .5f + 3f));
        }

        private static Vector2 ClampAnchor(Vector2 anchor)
        {
            return new Vector2(
                Mathf.Clamp(anchor.x, 0f, BoardLayout.BoardArtworkWidthPixels - PopupWidth),
                Mathf.Clamp(anchor.y, 0f, BoardLayout.BoardArtworkHeightPixels - PopupHeight));
        }

        private void Recycle(PopupState popup)
        {
            popup.ScheduledItem?.Pause();
            popup.ScheduledItem = null;
            popup.InUse = false;
            popup.Label.style.display = DisplayStyle.None;
        }

        private static float EvaluateScale(float progress)
        {
            if (progress < .12f)
                return Mathf.Lerp(.7f, 1.2f, EaseOutCubic(progress / .12f));
            if (progress < .24f)
                return Mathf.Lerp(1.2f, 1f, EaseOutCubic((progress - .12f) / .12f));
            return 1f;
        }

        private static float EvaluateShakeAngle(float progress)
        {
            return EvaluateShakeWave(progress) * 25f;
        }

        private static float EvaluateShakeWave(float progress)
        {
            if (progress > .58f) return 0f;
            float localProgress = progress / .58f;
            return Mathf.Sin(localProgress * Mathf.PI * 8f) * (1f - localProgress);
        }

        private static float EaseOutCubic(float value)
        {
            value = Mathf.Clamp01(value);
            return 1f - Mathf.Pow(1f - value, 3f);
        }

        private static float SmoothStep(float from, float to, float value)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
        }

        private sealed class PopupState
        {
            public PopupState(Label label) => Label = label;

            public Label Label { get; }
            public IVisualElementScheduledItem ScheduledItem { get; set; }
            public Vector2 Anchor { get; set; }
            public float StartedAt { get; set; }
            public bool InUse { get; set; }
        }
    }
}
