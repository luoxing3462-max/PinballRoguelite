using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public sealed class PinballBoard
    {
        // Matches the PSD launcher marble centre (board artwork pixel 655, 535).
        public static readonly Vector2 LaunchOrigin = BoardLayout.LauncherTrack.Origin;
        public const float LaunchExitX = BoardLayout.LauncherTrack.ExitX;
        // Matches the upper end of the right-hand launcher rail in BoardFrame.
        public const float LaunchExitY = BoardLayout.LauncherTrack.ExitY;
        public const float LeftWallCenterX = -4.82f;
        public const float LeftWallWidth = 0.14f;
        public const float ChannelInnerWallX = BoardLayout.LauncherTrack.InnerWallX;
        public const float PlayfieldRightEdgeX = 3.65f;
        // These authored pixel positions are shared with the UI Toolkit preview.  Do not derive
        // them from PlayfieldBounds.width: the render texture displays the complete 670 px art.
        public static readonly float BumperLayoutLeft = BoardLayout.ArtworkToWorld(BoardLayout.BumperLayout.LeftPegCenterArtworkPixels, 0f).x;
        public static readonly float BumperLayoutRight = BoardLayout.ArtworkToWorld(BoardLayout.BumperLayout.RightPegCenterArtworkPixels, 0f).x;
        public static readonly float BumperSymmetryAxisX = (BumperLayoutLeft + BumperLayoutRight) * 0.5f;
        public static readonly float BumperLayoutTop = BoardLayout.ArtworkToWorld(0f, BoardLayout.BumperLayout.TopPegCenterArtworkPixels).y;
        public static readonly float BumperLayoutBottom = BoardLayout.ArtworkToWorld(0f, BoardLayout.BumperLayout.BottomPegCenterArtworkPixels).y;
        private const float BoundaryThickness = 0.12f;
        // The left rim is the only side without a launcher opening. Give it a wider invisible
        // collision face so a continuous marble cannot graze the painted edge and linger there.
        // This expands physics inward only; the authored BoardFrame remains unchanged.
        private const float LeftBoundaryThickness = 0.26f;
        // The physical rails sit behind the launcher artwork. Their thinner collision faces
        // preserve the pictured lane while leaving clearance for the 0.482-unit marble.
        private const float LauncherChannelWallThickness = 0.045f;
        // Matches the rounded inner lip of the 670 x 660 BoardBackground artwork.
        // This is physics-only; BoardFrame remains the sole renderer for the rim.
        private const float BoardCornerRadius = 0.42f;
        private const float BottomExitHeightRatio = 0.125f;
        private const float LauncherEntranceLowerRatio = 0.80f;
        private const float LauncherEntranceUpperRatio = 0.975f;
        private const float LauncherChannelBottomY = BoardLayout.LauncherTrack.BottomY;
        private const float LauncherTurnY = LaunchExitY;
        private const float FigmaBoardBackgroundAspect = 670f / 660f;
        private const float FigmaBoardArtWidth = 670f;
        private const float FigmaBoardArtHeight = 660f;
        // The left rim must remain continuous alongside the leftmost multiplier slot. Stopping
        // it above the slot creates a narrow concave pocket with the first divider where a
        // marble can retain enough velocity to evade the low-speed settlement safeguard.
        private static readonly float LeftSettlementWallBottomY = BoardLayout.ArtworkToWorld(0f,
            BoardLayout.MultiplierSlots.ArtworkTopPixels + BoardLayout.MultiplierSlots.ArtworkHeightPixels).y;
        public const int SlopeBaffleCount = BoardLayout.PegLayout.SlopeBaffleCount;
        private static readonly Vector2 LauncherMarbleArtSize = Vector2.one * 0.482f;
        // The explosion art is 50 x 55 px at the board's 0.016 world-units-per-pixel scale.
        // Its 50 px body sits above a 5 px painted shadow, hence the +2.5 px center offset.
        private static readonly Vector2 ExplosionPegVisualSize = new Vector2(0.80f, 0.88f);
        private static readonly Vector3 ExplosionPegVisualOffset = new Vector3(0f, 0.04f, 0f);
        private static readonly Vector2 playfieldCenter = BoardLayout.BoardBounds.center;
        private static readonly Vector2 playfieldSize = BoardLayout.BoardBounds.size;
        public Transform Root { get; private set; }
        public Bounds PlayfieldBounds { get; private set; }
        public int LayoutSeed { get; private set; }
        public int LayoutTemplateIndex { get; private set; }
        public string LayoutTemplateName { get; private set; }
        public int LayoutRowCount { get; private set; }
        public int LayoutColumnCount { get; private set; }
        public IReadOnlyList<Vector2> BumperPositions => bumperPositions;
        public IReadOnlyList<Vector2> SlopeBafflePositions => slopeBafflePositions;
        public BumperLayoutSettings LayoutSettings => layoutSettings;
        public IReadOnlyList<float> SettlementSlotMultipliers => settlementSlotMultipliers;

        private readonly BumperLayoutSettings layoutSettings;
        private readonly RandomMultiplierSlotSettings randomMultiplierSlotSettings;
        private GameObject marblePrefab;
        private GameObject bumperPrefab;
        private GameObject scoringZonePrefab;
        private readonly BattleArtCatalog battleArt;
        private SpriteRenderer launcherSpringVisual;
        private SpriteRenderer launcherCapVisual;
        private SpriteRenderer loadedMarbleVisual;
        private bool launcherArtworkVisible = true;
        private bool isLauncherLoaded;
        private readonly List<Marble> activeMarbles = new List<Marble>();
        private readonly List<Vector2> bumperPositions = new List<Vector2>();
        private readonly List<Vector2> slopeBafflePositions = new List<Vector2>();
        private readonly List<Bumper2D> bumpers = new List<Bumper2D>();
        private readonly Dictionary<string, Bumper2D> bumpersBySlot = new Dictionary<string, Bumper2D>();
        private readonly List<float> settlementSlotMultipliers = new List<float>();
        public ScoringZone StarZone { get; private set; }

        public PinballBoard(BumperLayoutSettings bumperLayoutSettings = null, BattleArtCatalog visualArt = null,
            RandomMultiplierSlotSettings randomSlotSettings = null)
        {
            layoutSettings = bumperLayoutSettings ?? new BumperLayoutSettings();
            battleArt = visualArt ?? Resources.Load<BattleArtCatalog>("UI/Battle/BattleArtCatalog");
            randomMultiplierSlotSettings = randomSlotSettings ?? new RandomMultiplierSlotSettings();
        }

        public void Build(LevelConfig config, int? layoutSeed = null)
        {
            Build(config, null, layoutSeed);
        }

        public void Build(LevelConfig config, RunEffects effects, int? layoutSeed = null, Transform physicsParent = null)
        {
            LayoutSeed = layoutSeed ?? System.Guid.NewGuid().GetHashCode();
            bumperPositions.Clear();
            slopeBafflePositions.Clear();
            bumpers.Clear();
            bumpersBySlot.Clear();
            var rootObject = new GameObject("PhysicsWorld");
            Root = rootObject.transform;
            if (physicsParent != null)
            {
                physicsParent.GetComponent<PlayfieldPhysicsHost>()?.PrepareForWorldPhysics();
                Root.SetParent(physicsParent, true);
            }
            marblePrefab = Resources.Load<GameObject>("Prefabs/Marble");
            bumperPrefab = Resources.Load<GameObject>("Prefabs/Bumper");
            scoringZonePrefab = Resources.Load<GameObject>("Prefabs/ScoringZone");

            PlayfieldBounds = new Bounds(playfieldCenter, playfieldSize);
            var boardBackgroundSize = new Vector2(PlayfieldBounds.size.y * FigmaBoardBackgroundAspect, PlayfieldBounds.size.y);
            CreateDecoration("BoardBackground", PlayfieldBounds.center, boardBackgroundSize, GamePalette.Panel, -20,
                battleArt != null ? battleArt.BoardTexture : null);

            var guideMaterial = new PhysicsMaterial2D("GuideMaterial") { bounciness = 0.10f, friction = 0.01f };
            CreatePlayfieldBoundaries(PlayfieldBounds, guideMaterial);
            float channelHeight = LauncherTurnY - LauncherChannelBottomY;
            float channelCenterY = (LauncherTurnY + LauncherChannelBottomY) * 0.5f;
            float channelClearWidth = BoardLayout.LauncherTrack.OuterWallX - ChannelInnerWallX - LauncherChannelWallThickness;
            float minimumChannelClearWidth = LauncherMarbleArtSize.x + 0.10f;
            if (channelClearWidth < minimumChannelClearWidth)
                throw new System.InvalidOperationException("Launcher channel is narrower than the marble collision diameter.");
            CreateWall("ChannelInnerWall", new Vector2(ChannelInnerWallX, channelCenterY), new Vector2(LauncherChannelWallThickness, channelHeight), 0f, guideMaterial);
            CreateWall("ChannelOuterWall", new Vector2(BoardLayout.LauncherTrack.OuterWallX, channelCenterY), new Vector2(LauncherChannelWallThickness, channelHeight), 0f, guideMaterial);

            Vector2 turnCenter = new Vector2(3.868f, LauncherTurnY);
            CreateArc("OuterArc", turnCenter, 1.00f, 0.09f, 24, guideMaterial);
            // The old diagonal deflector formed a closed wedge with the outer rail, so a marble
            // could stop at the top of the launcher. The curved outer wall remains physical;
            // Marble.ConfigureLauncherGuide supplies the matching force while it is in this
            // channel, then releases the marble into the open playfield.

            CreateLauncherVisual();
            CreateBumpers(config);
            CreateScoringBins();
        }

        public Marble SpawnMarble(string kind, Vector2 position, Vector2 initialImpulse, bool canSplit,
            float childCollisionMultiplier = 1f, bool useLauncherGuide = false)
        {
            GameObject go;
            if (marblePrefab != null)
                go = Object.Instantiate(marblePrefab, position, Quaternion.identity, Root);
            else
            {
                go = new GameObject("Marble");
                go.transform.SetParent(Root);
                go.transform.position = position;
                go.AddComponent<Marble>();
            }
            var marble = go.GetComponent<Marble>();
            if (battleArt != null && battleArt.LauncherLoadedMarble != null)
                marble.SetVisualSprite(battleArt.LauncherLoadedMarble, LauncherMarbleArtSize);
            marble.Configure(kind, initialImpulse, canSplit, childCollisionMultiplier);
            if (useLauncherGuide)
                marble.ConfigureLauncherGuide(new Vector2(3.868f, LauncherTurnY), 0.62f, LaunchExitX);
            activeMarbles.Add(marble);
            return marble;
        }

        public IReadOnlyList<Marble> ActiveMarbles => activeMarbles;
        public IReadOnlyList<Bumper2D> Bumpers => bumpers;

        public Bumper2D GetBumper(string slotId)
        {
            return !string.IsNullOrEmpty(slotId) && bumpersBySlot.TryGetValue(slotId, out Bumper2D bumper) ? bumper : null;
        }

        /// <summary>
        /// Installs trigger presentation without altering the bumper's shared physics shape.
        /// </summary>
        public void ApplyInstalledTriggerVisual(Bumper2D bumper, TriggerDefinition definition, int level)
        {
            if (bumper == null || definition == null) return;
            Sprite triggerSprite = battleArt != null ? battleArt.GetTriggerPeg(definition.Id) : null;
            bumper.InstallTrigger(definition, level, triggerSprite == null);
            if (triggerSprite != null) bumper.SetVisualSprite(triggerSprite, ExplosionPegVisualSize, ExplosionPegVisualOffset);
        }

        public void SetLauncherLoaded(bool visible, string kind)
        {
            isLauncherLoaded = visible;
            if (loadedMarbleVisual == null) return;
            loadedMarbleVisual.enabled = visible && launcherArtworkVisible;
            // The loaded marble and launched marble share the same PSD sprite. Do not tint
            // the authored artwork by kind, otherwise its original highlights and colours
            // change between the launcher and the playfield.
            loadedMarbleVisual.color = battleArt != null && battleArt.LauncherLoadedMarble != null
                ? Color.white
                : MarbleCatalog.Get(kind).Color;
        }

        /// <summary>
        /// UI Toolkit owns the animated launcher artwork in BattleUI_V2. The board keeps only
        /// its launch rails and physics; hiding these legacy world sprites prevents a stationary
        /// copy from appearing behind the moving spring, cap, and loaded marble.
        /// </summary>
        public void SetLauncherArtworkVisible(bool visible)
        {
            launcherArtworkVisible = visible;
            if (launcherSpringVisual != null) launcherSpringVisual.enabled = visible;
            if (launcherCapVisual != null) launcherCapVisual.enabled = visible;
            if (loadedMarbleVisual != null) loadedMarbleVisual.enabled = visible && isLauncherLoaded;
        }

        public void Forget(Marble marble)
        {
            activeMarbles.Remove(marble);
        }

        public void DestroyAllMarbles()
        {
            foreach (var marble in new List<Marble>(activeMarbles))
                if (marble != null) Object.Destroy(marble.gameObject);
            activeMarbles.Clear();
        }

        public void Dispose()
        {
            if (Root != null) Object.Destroy(Root.gameObject);
            activeMarbles.Clear();
            bumpers.Clear();
            bumpersBySlot.Clear();
        }

        private void CreateBumpers(LevelConfig config)
        {
            LayoutTemplateIndex = 0;
            LayoutTemplateName = "UniformStaggered";
            List<GridPoint> points = CreateStaggeredGrid();
            layoutSettings.Validate(points.Count);
            var generated = new List<Vector2>();
            foreach (GridPoint point in points)
                AddSafeBumper(point, generated, config.BumperPoints);
        }

        private List<GridPoint> CreateStaggeredGrid()
        {
            int[] rowCounts = CreateRowCounts(layoutSettings.TotalBumperCount);
            LayoutRowCount = rowCounts.Length;
            LayoutColumnCount = 0;
            foreach (int count in rowCounts) LayoutColumnCount = Mathf.Max(LayoutColumnCount, count);

            const float verticalInset = 0f;
            var verticalSpacing = (BumperLayoutTop - BumperLayoutBottom) / (LayoutRowCount - 1);
            float horizontalSpan = LayoutColumnCount - 1;
            float horizontalSpacing = (BumperLayoutRight - BumperLayoutLeft) / horizontalSpan;
            var points = new List<GridPoint>(layoutSettings.TotalBumperCount);
            for (var row = 0; row < LayoutRowCount; row++)
            {
                int columns = rowCounts[row];
                float y = BumperLayoutTop - verticalInset - verticalSpacing * row;
                float rowPhase = GetStaggeredRowPhase(row, LayoutRowCount);
                for (var column = 0; column < columns; column++)
                {
                    float centeredColumn = column - (columns - 1) * 0.5f;
                    float x = BumperSymmetryAxisX + (centeredColumn + rowPhase) * horizontalSpacing;
                    points.Add(new GridPoint(new Vector2(x, y), $"R{row + BoardLayout.PegLayout.FirstSlotRowIndex}C{column}"));
                }
            }
            return points;
        }

        private static float GetStaggeredRowPhase(int row, int rowCount)
        {
            // Four-column rows are naturally centred between the five-column row's pegs.
            // An extra phase would skew the honeycomb pattern toward one wall.
            if (rowCount == 4) return 0f;
            if (rowCount == 5)
            {
                if (row == 1) return 0.25f;
                if (row == 3) return -0.25f;
            }
            return 0f;
        }

        private static int[] CreateRowCounts(int totalCount)
        {
            if (totalCount == BoardLayout.PegLayout.DefaultRoundPegCount)
                return (int[])BoardLayout.PegLayout.DefaultRows.Clone();
            int rowCount = totalCount <= 16 ? 4 : 5;
            var counts = new int[rowCount];
            int baseCount = totalCount / rowCount;
            for (var row = 0; row < rowCount; row++) counts[row] = baseCount;
            int remaining = totalCount - baseCount * rowCount;
            for (var pairOffset = 0; remaining >= 2 && pairOffset < rowCount / 2; pairOffset++)
            {
                counts[pairOffset]++;
                counts[rowCount - 1 - pairOffset]++;
                remaining -= 2;
            }
            if (remaining == 1) counts[rowCount / 2]++;
            return counts;
        }

        private void AddSafeBumper(GridPoint point, List<Vector2> existing, int points)
        {
            Vector2 position = point.Position;
            if (!IsBumperLayoutPositionAllowed(position) || !IsSafeBumperPosition(position, existing, layoutSettings.MinimumSpacing))
                throw new System.InvalidOperationException($"Bumper layout template {LayoutTemplateIndex} violates clearance at {position}.");
            existing.Add(position);
            CreateBumper(position, points, point.SlotId);
        }

        private static bool IsSafeBumperPosition(Vector2 candidate, List<Vector2> existing, float minimumSpacing)
        {
            foreach (var position in existing)
                if (Vector2.Distance(candidate, position) < minimumSpacing)
                    return false;
            return true;
        }

        public static bool IsBumperLayoutPositionAllowed(Vector2 position)
        {
            // Authored edge pegs intentionally sit on the legal board bounds. A tiny tolerance
            // prevents an equivalent float expression from rejecting a right/top edge peg.
            const float boundaryTolerance = 0.002f;
            return position.x >= BumperLayoutLeft - boundaryTolerance && position.x <= BumperLayoutRight + boundaryTolerance &&
                   position.y >= BumperLayoutBottom - boundaryTolerance && position.y <= BumperLayoutTop + boundaryTolerance;
        }

        private readonly struct GridPoint
        {
            public readonly Vector2 Position;
            public readonly string SlotId;

            public GridPoint(Vector2 position, string slotId)
            {
                Position = position;
                SlotId = slotId;
            }
        }

        private void CreateBumper(Vector2 position, int points, string slotId)
        {
            bumperPositions.Add(position);
            GameObject go;
            if (bumperPrefab != null)
                go = Object.Instantiate(bumperPrefab, position, Quaternion.identity, Root);
            else
            {
                go = new GameObject("Bumper");
                go.transform.SetParent(Root);
                go.transform.position = position;
                go.AddComponent<Bumper2D>();
            }
            var bumper = go.GetComponent<Bumper2D>();
            bumper.Configure(points, false, slotId);
            if (battleArt != null) bumper.SetVisualSprite(battleArt.NormalPeg);
            bumpers.Add(bumper);
            bumpersBySlot[slotId] = bumper;
        }

        private void CreatePlayfieldBoundaries(Bounds bounds, PhysicsMaterial2D material)
        {
            // BoardFrame itself is a UI Toolkit sprite. Convert its authored inner edge into
            // world space and build invisible 2D walls from it, so the ball collides with the
            // visible frame instead of an older, smaller placeholder playfield.
            var frameLeft = BoardLayout.ArtworkToWorld(0f, FigmaBoardArtHeight * .5f).x;
            var frameRight = BoardLayout.ArtworkToWorld(BoardLayout.BoardFramePhysics.MainBoardRightArtworkPixels,
                FigmaBoardArtHeight * .5f).x;
            var frameTop = BoardLayout.ArtworkToWorld(FigmaBoardArtWidth * .5f, 0f).y;
            // The artwork between these two coordinates is 620 px wide. Keep the *inner faces*
            // of the invisible side walls on those exact coordinates. Centering a wall inside the
            // artwork shortens the actual playable width and exposes an unpainted collision strip.
            var playfieldLeft = frameLeft;
            var playfieldRight = frameRight;
            var leftWallCenter = playfieldLeft - LeftBoundaryThickness * .5f;
            var rightWallCenter = playfieldRight + BoundaryThickness * .5f;
            var top = frameTop - BoundaryThickness * .5f;
            var bottomOpeningTop = Mathf.Lerp(bounds.min.y, bounds.max.y, BottomExitHeightRatio);
            var entranceLower = Mathf.Lerp(bounds.min.y, bounds.max.y, LauncherEntranceLowerRatio);
            var entranceUpper = Mathf.Lerp(bounds.min.y, bounds.max.y, LauncherEntranceUpperRatio);
            var cornerRadius = Mathf.Min(BoardCornerRadius, (top - bottomOpeningTop) * 0.25f);
            var roundedLeftTop = top - cornerRadius;

            float leftWallBottom = Mathf.Min(bottomOpeningTop, LeftSettlementWallBottomY);
            CreateWall("LeftWall", new Vector2(leftWallCenter, (leftWallBottom + roundedLeftTop) * 0.5f),
                new Vector2(LeftBoundaryThickness, roundedLeftTop - leftWallBottom), 0f, material);
            CreateWall("TopWall", new Vector2((playfieldLeft + cornerRadius + playfieldRight) * 0.5f, top),
                new Vector2(playfieldRight - playfieldLeft - cornerRadius, BoundaryThickness), 0f, material);
            CreateWall("RightWall", new Vector2(rightWallCenter, (bottomOpeningTop + entranceLower) * 0.5f),
                new Vector2(BoundaryThickness, entranceLower - bottomOpeningTop), 0f, material);
            CreateWall("RightWallTop", new Vector2(rightWallCenter, (entranceUpper + top) * 0.5f),
                new Vector2(BoundaryThickness, top - entranceUpper), 0f, material);
            CreateArcRange("TopLeftCorner", new Vector2(playfieldLeft + cornerRadius, top - cornerRadius), cornerRadius,
                BoundaryThickness, 5, 90f, 180f, material);
            CreateOneWayEntranceGate(new Vector2(rightWallCenter, (entranceLower + entranceUpper) * 0.5f),
                new Vector2(BoundaryThickness, entranceUpper - entranceLower), material);
        }

        private void CreateOneWayEntranceGate(Vector2 position, Vector2 size, PhysicsMaterial2D material)
        {
            var go = new GameObject("LauncherEntryGate");
            go.transform.SetParent(Root);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
            var localSize = new Vector2(size.y, size.x);
            var collider = go.AddComponent<BoxCollider2D>();
            collider.size = localSize;
            collider.usedByEffector = true;
            collider.sharedMaterial = material;
            var effector = go.AddComponent<PlatformEffector2D>();
            effector.useOneWay = true;
            effector.useOneWayGrouping = true;
            effector.surfaceArc = 180f;
        }

        private void CreateScoringBins()
        {
            BoardLayout.MultiplierSlots.Slot[] slots = BoardLayout.MultiplierSlots.FixedOrder;
            if (slots.Length != BoardLayout.MultiplierSlots.Count)
                throw new System.InvalidOperationException("The board requires exactly eight multiplier slot definitions.");

            // Both rendering and physics deliberately use the BoardLayout artwork mapping.
            // The prior version used the cropped PlayfieldBounds width here, which made the
            // strip about 20% too narrow and left large empty margins at both sides.
            float stripLeft = BoardLayout.ArtworkToWorld(BoardLayout.MultiplierSlots.EffectiveLeftArtworkPixels, 0f).x;
            float stripRight = BoardLayout.ArtworkToWorld(BoardLayout.MultiplierSlots.EffectiveRightArtworkPixels, 0f).x;
            float dividerWidth = BoardLayout.ArtworkToWorld(BoardLayout.MultiplierSlots.DividerArtworkWidthPixels, 0f).x
                - BoardLayout.ArtworkToWorld(0f, 0f).x;
            float slotWidth = (stripRight - stripLeft - dividerWidth * (slots.Length - 1)) / slots.Length;
            float stripTop = BoardLayout.MultiplierSlots.ArtworkTopPixels;
            float stripBottom = stripTop + BoardLayout.MultiplierSlots.ArtworkHeightPixels;
            float zoneHeight = Mathf.Abs(BoardLayout.ArtworkToWorld(0f, stripBottom).y - BoardLayout.ArtworkToWorld(0f, stripTop).y);
            float dividerTop = stripTop - (BoardLayout.MultiplierSlots.ArtworkDividerHeightPixels - BoardLayout.MultiplierSlots.ArtworkHeightPixels) * .5f;
            float dividerHeight = Mathf.Abs(BoardLayout.ArtworkToWorld(0f, dividerTop + BoardLayout.MultiplierSlots.ArtworkDividerHeightPixels).y
                - BoardLayout.ArtworkToWorld(0f, dividerTop).y);
            float binCenterY = BoardLayout.ArtworkToWorld(FigmaBoardArtWidth * .5f, (stripTop + stripBottom) * .5f).y;

            settlementSlotMultipliers.Clear();
            for (var i = 0; i < slots.Length; i++)
            {
                BoardLayout.MultiplierSlots.Slot definition = slots[i];
                float multiplier = i == 1 ? randomMultiplierSlotSettings.RollMultiplier() : definition.Multiplier;
                if (i == 1)
                    definition = new BoardLayout.MultiplierSlots.Slot(multiplier, false, GetMultiplierSlotColor(multiplier));
                Vector2 center = new Vector2(stripLeft + slotWidth * .5f + i * (slotWidth + dividerWidth), binCenterY);
                Vector2 zoneSize = new Vector2(slotWidth, zoneHeight);
                ScoringZone zone = CreateScoringZone(center, zoneSize, multiplier, definition.Color);
                if (definition.IsStar)
                {
                    zone.ConfigureStar(zoneSize, GamePalette.Yellow);
                    StarZone = zone;
                }
                settlementSlotMultipliers.Add(definition.IsStar ? 0f : multiplier);
                Sprite slotArt = GetSlotArt(definition);
                if (slotArt != null) zone.SetVisualSprite(slotArt);
                else if (definition.IsStar) CreateWorldLabel("★", center + new Vector2(0f, -0.15f), 44, Color.white);
                else CreateWorldLabel(zone.DisplayLabel, center + new Vector2(0f, -0.15f), 38, Color.white);

                if (i >= slots.Length - 1) continue;
                float dividerX = center.x + slotWidth * .5f + dividerWidth * .5f;
                // The painted divider extends slightly above the slot artwork. Keeping that
                // overhang on the BoxCollider2D creates a concave trap with the lower end of
                // LeftWall: its clearance is narrower than a marble diameter. Preserve the
                // full-size sprite, but limit the physical divider to the actual score zone.
                CreateWall("BinDivider", new Vector2(dividerX, binCenterY), new Vector2(dividerWidth, dividerHeight), 0f, null,
                    new Vector2(dividerWidth, zoneHeight));
            }
        }

        private static Color GetMultiplierSlotColor(float multiplier)
        {
            if (Mathf.Approximately(multiplier, 1f)) return new Color(0.10f, 0.45f, 0.55f, 0.86f);
            if (Mathf.Approximately(multiplier, 2f)) return new Color(0.10f, 0.23f, 0.55f, 0.82f);
            return new Color(0.38f, 0.18f, 0.58f, 0.86f);
        }

        private Sprite GetSlotArt(BoardLayout.MultiplierSlots.Slot definition)
        {
            if (battleArt == null) return null;
            if (definition.IsStar) return battleArt.StarSlot;
            if (Mathf.Approximately(definition.Multiplier, 1f)) return battleArt.SlotX1;
            if (Mathf.Approximately(definition.Multiplier, 2f)) return battleArt.SlotX2;
            if (Mathf.Approximately(definition.Multiplier, 3f)) return battleArt.SlotX3;
            return null;
        }

        private ScoringZone CreateScoringZone(Vector2 position, Vector2 size, float rule, Color color)
        {
            GameObject go;
            if (scoringZonePrefab != null)
                go = Object.Instantiate(scoringZonePrefab, position, Quaternion.identity, Root);
            else
            {
                go = new GameObject("ScoringZone");
                go.transform.SetParent(Root);
                go.transform.position = position;
                go.AddComponent<ScoringZone>();
            }
            var zone = go.GetComponent<ScoringZone>();
            zone.ConfigureFixed(rule, size, color);
            return zone;
        }

        private void CreateArc(string name, Vector2 center, float radius, float thickness, int segments,
            PhysicsMaterial2D material)
        {
            CreateArcRange(name, center, radius, thickness, segments, 0f, 90f, material);
        }

        private void CreateArcRange(string name, Vector2 center, float radius, float thickness, int segments,
            float startAngle, float endAngle, PhysicsMaterial2D material)
        {
            for (var i = 0; i < segments; i++)
            {
                var a0 = Mathf.Lerp(startAngle, endAngle, (float)i / segments);
                var a1 = Mathf.Lerp(startAngle, endAngle, (float)(i + 1) / segments);
                var mid = (a0 + a1) * 0.5f;
                var radians = mid * Mathf.Deg2Rad;
                var position = center + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
                var length = Mathf.Max(0.09f, radius * (a1 - a0) * Mathf.Deg2Rad * 1.25f);
                CreateWall(name + i, position, new Vector2(length, thickness), mid + 90f, material);
            }
        }

        private void CreateWall(string name, Vector2 position, Vector2 size, float rotation,
            PhysicsMaterial2D material, Vector2? colliderSize = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
            var collider = go.AddComponent<BoxCollider2D>();
            collider.size = colliderSize ?? size;
            if (material != null) collider.sharedMaterial = material;
            var sprite = name == "BinDivider" && battleArt != null ? battleArt.SlotDivider : null;
            if (sprite != null) AddWorldVisual(go.transform, sprite, Color.white, size, 1);
        }

        private SpriteRenderer CreateDecoration(string name, Vector2 position, Vector2 size, Color color, int order, Sprite sprite = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root);
            go.transform.position = position;
            return AddWorldVisual(go.transform, sprite, color, size, order);
        }

        private void CreateLauncherVisual()
        {
            // The launcher art is positioned from the original 750 x 1334 PSD. Its physical
            // launch origin remains independent, so changing this visual never shifts a collider
            // or alters the launch trajectory.
            launcherSpringVisual = CreateDecoration("LauncherSpring", BoardLayout.ArtworkToWorld(654.5f, 579.5f), new Vector2(0.465f, 0.530f), GamePalette.Green, 3, battleArt != null ? battleArt.LauncherSpring : null);
            if (battleArt != null && battleArt.LauncherSpringCap != null)
                launcherCapVisual = CreateDecoration("LauncherSpringCap", BoardLayout.ArtworkToWorld(654.5f, 556f), new Vector2(0.497f, 0.225f), Color.white, 3, battleArt.LauncherSpringCap);
            var loaded = new GameObject("LoadedMarble");
            loaded.transform.SetParent(Root);
            loaded.transform.position = BoardLayout.ArtworkToWorld(655f, 535f);
            loadedMarbleVisual = AddWorldVisual(loaded.transform, battleArt != null ? battleArt.LauncherLoadedMarble : null, GamePalette.Cyan, LauncherMarbleArtSize, 4);
        }

        private static SpriteRenderer AddWorldVisual(Transform parent, Sprite sprite, Color color, Vector2 size, int order)
        {
            var visual = SpriteFactory.AddVisual(parent, sprite ?? SpriteFactory.Square, sprite != null ? Color.white : color, size, order);
            if (sprite != null && sprite.bounds.size.x > 0f && sprite.bounds.size.y > 0f)
                visual.transform.localScale = new Vector3(size.x / sprite.bounds.size.x, size.y / sprite.bounds.size.y, 1f);
            return visual;
        }

        private void CreateWorldLabel(string value, Vector2 position, int fontSize, Color color)
        {
            var go = new GameObject("MultiplierLabel");
            go.transform.SetParent(Root);
            go.transform.position = position;
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = value;
            mesh.font = UiFactory.RuntimeFont;
            mesh.fontSize = fontSize;
            mesh.characterSize = 0.045f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            var renderer = mesh.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mesh.font.material;
            renderer.sortingOrder = 3;
        }
    }
}
