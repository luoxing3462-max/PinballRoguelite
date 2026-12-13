using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    [UxmlElement]
    public partial class BearPatternElement : VisualElement
    {
        private const int QuadsPerBatch = 4096;
        private readonly VisualElement tiles;
        private readonly IVisualElementScheduledItem animation;
        private BearPatternSettings settings;
        private bool paused;
        private int rows, columns;
        private float pitchX, pitchY, stagger;
        private Vector2 phase, velocity, iconSize;

        [UxmlAttribute]
        public BearPatternSettings Settings
        {
            get => settings;
            set
            {
                settings = value;
                Configure();
            }
        }

        public BearPatternElement()
        {
            pickingMode = PickingMode.Ignore;
            style.overflow = Overflow.Hidden;
            tiles = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            tiles.style.position = Position.Absolute;
            tiles.generateVisualContent += DrawTiles;
            Add(tiles);
            RegisterCallback<GeometryChangedEvent>(_ => ResizeTiles());
            animation = schedule.Execute(() => Advance(Time.unscaledDeltaTime)).Every(0);
            animation.Pause();
        }

        public void SetPaused(bool value)
        {
            paused = value;
            UpdateSchedule();
        }

        private void UpdateSchedule()
        {
            if (Application.isPlaying && !paused && settings != null && settings.texture != null &&
                settings.opacity > 0f && settings.speed > 0f)
                animation.Resume();
            else
                animation.Pause();
        }

        private void Configure()
        {
            if (settings != null && settings.texture != null)
            {
                pitchX = Mathf.Max(16f, settings.columnRepeat);
                pitchY = Mathf.Max(16f, settings.rowSpacing);
                stagger = Mathf.Repeat(settings.alternateRowOffset, pitchX);
                float width = Mathf.Max(1f, settings.iconWidth);
                iconSize = new Vector2(width, width * settings.texture.height / settings.texture.width);
                float radians = settings.direction * Mathf.Deg2Rad;
                velocity = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * Mathf.Max(0, settings.speed);
                tiles.style.opacity = Mathf.Clamp01(settings.opacity);
                phase = Vector2.zero;
                tiles.style.translate = new Translate(0, 0, 0);
            }
            tiles.style.display = settings != null && settings.texture != null ? DisplayStyle.Flex : DisplayStyle.None;
            ResizeTiles();
            UpdateSchedule();
        }

        private void ResizeTiles()
        {
            if (settings == null || settings.texture == null || !(layout.width > 0) || !(layout.height > 0)) return;

            // One horizontal period and two rows cover a full wrap of the staggered lattice.
            float halfWidth = iconSize.x * .5f;
            float halfHeight = iconSize.y * .5f;
            int leftColumns = Mathf.CeilToInt(halfWidth / pitchX) + 2;
            int topRows = Mathf.CeilToInt(halfHeight / pitchY) + 2;
            topRows += topRows % 2;
            columns = leftColumns + Mathf.CeilToInt((layout.width + pitchX + halfWidth) / pitchX) + 1;
            rows = topRows + Mathf.CeilToInt((layout.height + pitchY * 2f + halfHeight) / pitchY) + 1;
            tiles.style.left = -leftColumns * pitchX;
            tiles.style.top = -topRows * pitchY;
            tiles.style.width = columns * pitchX;
            tiles.style.height = rows * pitchY;
            tiles.MarkDirtyRepaint();
        }

        private void Advance(float seconds)
        {
            if (seconds <= 0f || velocity == Vector2.zero) return;
            // Keep offsets near the origin and wrap only by translations that preserve the lattice.
            phase.x = Mathf.Repeat(phase.x + velocity.x * seconds, pitchX);
            phase.y = Mathf.Repeat(phase.y + velocity.y * seconds, pitchY * 2f);
            tiles.style.translate = new Translate(phase.x, phase.y, 0);
        }

        private void DrawTiles(MeshGenerationContext context)
        {
            if (settings == null || settings.texture == null) return;
            int total = rows * columns;
            for (int first = 0; first < total; first += QuadsPerBatch)
            {
                int count = Mathf.Min(QuadsPerBatch, total - first);
                var mesh = context.Allocate(count * 4, count * 6, settings.texture);
                for (int index = 0; index < count; index++)
                {
                    int tile = first + index;
                    int row = tile / columns;
                    int column = tile % columns;
                    float left = column * pitchX + (row % 2 == 0 ? 0f : stagger) - iconSize.x * .5f;
                    float top = row * pitchY - iconSize.y * .5f;
                    float right = left + iconSize.x;
                    float bottom = top + iconSize.y;

                    mesh.SetNextVertex(Corner(left, bottom, 0, 0));
                    mesh.SetNextVertex(Corner(left, top, 0, 1));
                    mesh.SetNextVertex(Corner(right, top, 1, 1));
                    mesh.SetNextVertex(Corner(right, bottom, 1, 0));
                    int vertex = index * 4;
                    mesh.SetNextIndex((ushort)vertex);
                    mesh.SetNextIndex((ushort)(vertex + 1));
                    mesh.SetNextIndex((ushort)(vertex + 2));
                    mesh.SetNextIndex((ushort)(vertex + 2));
                    mesh.SetNextIndex((ushort)(vertex + 3));
                    mesh.SetNextIndex((ushort)vertex);
                }
            }
        }

        private static Vertex Corner(float x, float y, float u, float v) => new Vertex
        {
            position = new Vector3(x, y, Vertex.nearZ),
            tint = Color.white,
            uv = new Vector2(u, v)
        };
    }
}
