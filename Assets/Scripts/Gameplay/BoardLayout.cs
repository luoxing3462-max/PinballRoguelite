using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>
    /// Shared, art-aligned layout data for the pinball board. UI Toolkit presents the artwork
    /// while PinballBoard owns world-space colliders; both use this stable coordinate source.
    /// </summary>
    public static class BoardLayout
    {
        public const float BoardArtworkWidthPixels = 670f;
        public const float BoardArtworkHeightPixels = 660f;
        public static readonly Bounds BoardBounds = new Bounds(new Vector2(-0.55f, 0.08f), new Vector2(8.55f, 10.6f));

        public static Vector2 ArtworkToWorld(float artworkX, float artworkY)
        {
            float artworkWidthInWorld = BoardBounds.size.y * BoardArtworkWidthPixels / BoardArtworkHeightPixels;
            float left = BoardBounds.center.x - artworkWidthInWorld * .5f;
            float top = BoardBounds.center.y + BoardBounds.size.y * .5f;
            return new Vector2(left + artworkX / BoardArtworkWidthPixels * artworkWidthInWorld,
                top - artworkY / BoardArtworkHeightPixels * BoardBounds.size.y);
        }

        /// <summary>
        /// Converts a board-world position back into the authored board-art coordinate system.
        /// UI Toolkit uses this for transient overlays while the physics board stays in world space.
        /// </summary>
        public static Vector2 WorldToArtwork(Vector2 worldPosition)
        {
            float artworkWidthInWorld = BoardBounds.size.y * BoardArtworkWidthPixels / BoardArtworkHeightPixels;
            float left = BoardBounds.center.x - artworkWidthInWorld * .5f;
            float top = BoardBounds.center.y + BoardBounds.size.y * .5f;
            return new Vector2(
                (worldPosition.x - left) / artworkWidthInWorld * BoardArtworkWidthPixels,
                (top - worldPosition.y) / BoardBounds.size.y * BoardArtworkHeightPixels);
        }

        public static class PegLayout
        {
            // Four staggered rows span the authored playfield from the upper collision band to
            // the multiplier clearance at the bottom.
            public static readonly int[] DefaultRows = { 4, 5, 4, 5 };
            public const int DefaultRoundPegCount = 18;
            public const int FirstSlotRowIndex = 1;
            public const int SlopeBaffleCount = 0;
        }

        public static class BumperLayout
        {
            public const float LeftPegCenterArtworkPixels = 53f;
            public const float RightPegCenterArtworkPixels = 560f;
            // First-row centre aligned with the upper playable band from the approved layout.
            // The remaining three rows distribute evenly down to BottomPegCenterArtworkPixels.
            public const float TopPegCenterArtworkPixels = 128.875f;
            public const float BottomPegCenterArtworkPixels = 507.5f;
        }

        /// <summary>
        /// Pixel boundaries of the playable interior inside the 724 x 714 BoardFrame art.
        /// The render texture starts 27 pixels inside that frame and is 670 x 660 pixels.
        /// These values keep invisible 2D walls aligned to the visible rim without attaching
        /// colliders to UI Toolkit elements.
        /// </summary>
        public static class BoardFramePhysics
        {
            public const float BackgroundInsetPixels = 27f;
            public const float MainBoardRightFramePixels = 647f;
            public const float MainBoardRightArtworkPixels = MainBoardRightFramePixels - BackgroundInsetPixels;
        }

        public static class MultiplierSlots
        {
            public const int Count = 8;
            public const float EffectiveLeftArtworkPixels = 0f;
            public const float EffectiveRightArtworkPixels = BoardFramePhysics.MainBoardRightArtworkPixels;
            public const float DividerArtworkWidthPixels = 22f;
            public const float ArtworkHeightPixels = 65f;
            public const float ArtworkDividerHeightPixels = 83f;
            // The multiplier strip is positioned in BoardFrame coordinates at y=623. The
            // render texture begins 27 pixels inside that frame, so physics uses y=596.
            public const float ArtworkTopPixels = 596f;

            public static readonly Slot[] FixedOrder =
            {
                new Slot(3f, false, new Color(0.38f, 0.18f, 0.58f, 0.86f)),
                // The second position is randomized by PinballBoard once per battle.
                // Keep a safe ×1 fallback here so no board definition can produce ×0.
                new Slot(1f, false, new Color(0.10f, 0.45f, 0.55f, 0.86f)),
                new Slot(1f, false, new Color(0.10f, 0.45f, 0.55f, 0.86f)),
                new Slot(2f, false, new Color(0.10f, 0.23f, 0.55f, 0.82f)),
                new Slot(0f, true, GamePalette.Yellow),
                new Slot(2f, false, new Color(0.10f, 0.23f, 0.55f, 0.82f)),
                new Slot(1f, false, new Color(0.10f, 0.45f, 0.55f, 0.86f)),
                new Slot(3f, false, new Color(0.38f, 0.18f, 0.58f, 0.86f))
            };

            public readonly struct Slot
            {
                public readonly float Multiplier;
                public readonly bool IsStar;
                public readonly Color Color;

                public Slot(float multiplier, bool isStar, Color color)
                {
                    Multiplier = multiplier;
                    IsStar = isStar;
                    Color = color;
                }
            }
        }

        public static class LauncherTrack
        {
            public static readonly Vector2 Origin = new Vector2(4.588f, -3.209f);
            public const float ExitX = 3.45f;
            public const float ExitY = 4.256f;
            // The marble artwork is 0.482 world units wide. Keep the invisible rail walls
            // just outside the painted channel so their inner faces leave a reliable physical
            // clearance instead of starting a launched marble in penetration.
            public const float InnerWallX = 4.235f;
            public const float OuterWallX = 4.945f;
            public const float BottomY = -4.80f;
        }
    }
}
