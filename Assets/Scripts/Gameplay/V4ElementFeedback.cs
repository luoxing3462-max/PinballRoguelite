using UnityEngine;
using UnityEngine.Rendering;

namespace PinballRoguelite
{
    internal sealed class V4ElementFeedback : MonoBehaviour
    {
        internal static readonly Color Fire = new Color(1f, .48f, .15f);
        internal static readonly Color Electric = new Color(.48f, .94f, 1f);

        private sealed class Stroke
        {
            public LineRenderer line;
            public Vector2 center;
            public float radius;
            public float time;
            public Color color;
        }

        private const float Lifetime = .22f;
        private const int RingSegments = 24;
        private readonly Stroke[] strokes = new Stroke[16];
        private int nextStroke;
        private Material lineMaterial;
        private AudioSource audioSource;
        private AudioClip explosionSound;
        private float nextSound;

        private void Awake()
        {
            lineMaterial = GetComponentInChildren<SpriteRenderer>()?.sharedMaterial;
            explosionSound = Resources.Load<AudioClip>("Gameplay/V4PegExplosion");
        }

        internal void Explosion(Vector2 center, float radius)
        {
            Ring(center, radius, Fire);
            if (explosionSound == null || Time.time < nextSound) return;
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                GameSettings.Current?.RouteSfx(audioSource);
                if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            }
            audioSource.PlayOneShot(explosionSound, .48f);
            nextSound = Time.time + .08f;
        }

        internal void Ring(Vector2 center, float radius, Color color)
        {
            Stroke stroke = Begin(color, RingSegments, true);
            stroke.center = center;
            stroke.radius = radius;
            DrawRing(stroke, .18f);
        }

        internal void Lightning(Vector2 start, Vector2 end)
        {
            Stroke stroke = Begin(Electric, 7, false);
            Vector2 perpendicular = Vector2.Perpendicular((end - start).normalized);
            float jitter = Mathf.Min(.14f, Vector2.Distance(start, end) * .12f);
            for (int i = 0; i < 7; i++)
            {
                Vector2 point = Vector2.Lerp(start, end, i / 6f);
                if (i > 0 && i < 6) point += perpendicular * (i % 2 == 0 ? -jitter : jitter);
                stroke.line.SetPosition(i, point);
            }
        }

        private Stroke Begin(Color color, int points, bool loop)
        {
            Stroke stroke = strokes[nextStroke];
            if (stroke == null)
            {
                var entry = new GameObject("ElementStroke");
                entry.transform.SetParent(transform, false);
                var line = entry.AddComponent<LineRenderer>();
                line.sharedMaterial = lineMaterial;
                line.sortingOrder = 12;
                line.numCapVertices = 3;
                stroke = strokes[nextStroke] = new Stroke { line = line };
            }
            nextStroke = (nextStroke + 1) % strokes.Length;
            stroke.time = 0f;
            stroke.color = color;
            stroke.line.positionCount = points;
            stroke.line.loop = loop;
            stroke.line.widthMultiplier = loop ? .11f : .085f;
            stroke.line.startColor = stroke.line.endColor = color;
            stroke.line.enabled = true;
            return stroke;
        }

        private void Update()
        {
            foreach (Stroke stroke in strokes)
            {
                if (stroke == null || !stroke.line.enabled) continue;
                stroke.time += Time.deltaTime;
                float t = Mathf.Clamp01(stroke.time / Lifetime);
                if (stroke.line.loop) DrawRing(stroke, Mathf.Lerp(.18f, 1f, t));
                Color color = stroke.color;
                color.a *= 1f - t;
                stroke.line.startColor = stroke.line.endColor = color;
                if (t >= 1f) stroke.line.enabled = false;
            }
        }

        private static void DrawRing(Stroke stroke, float progress)
        {
            float radius = stroke.radius * progress;
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = i * (2f * Mathf.PI / RingSegments);
                stroke.line.SetPosition(i, stroke.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        }

        internal static GameObject AttachBurn(Transform target)
        {
            var prefab = Resources.Load<GameObject>("Gameplay/V4BurnEffect");
            if (prefab != null && SystemInfo.supportsComputeShaders &&
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                var effect = Instantiate(prefab, target, false);
                effect.name = prefab.name;
                return effect;
            }

            var fallback = new GameObject("V4BurnEffect");
            fallback.transform.SetParent(target, false);
            fallback.transform.localPosition = Vector3.up * .25f;
            Sprite flame = Resources.Load<Sprite>("UI/Battle/V4/Layers/32_BurnPegIcon");
            SpriteFactory.AddVisual(fallback.transform, flame != null ? flame : SpriteFactory.Circle,
                flame != null ? Color.white : Fire, Vector2.one * .65f, 10);
            return fallback;
        }
    }
}
