using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>
    /// V4 owns only the new full-screen board loop.  The legacy PinballBoard remains intact so
    /// the prototype can be reverted without deleting its prefab, physics or score resources.
    /// </summary>
    public sealed partial class V4PinballBoard : IDisposable
    {
        private static readonly Bounds BoardBounds = new Bounds(Vector2.zero, new Vector2(8.4f, 12.4f));
        // Original design-to-world calibration; extending the camera below the board preserves this scale.
        private const float BoardRenderHeightPixels = 954f;
        internal static float WorldUnitsPerDesignPixel => BoardBounds.size.y / BoardRenderHeightPixels;
        // Centre of the capture element in design pixels. Its height fixes the world scale.
        private static Vector2 DesignToWorld(float x, float y) =>
            new Vector2(x - 379.5f, 543f - y) * WorldUnitsPerDesignPixel;
        // Match the resting top edge of .ammo-reserve-slot in BattleScreenV4.uss.
        private const float LauncherSpringTop = 776f;
        private static readonly Vector2 LauncherOrigin = DesignToWorld(701f, LauncherSpringTop - 17f);
        private static readonly Vector2 LauncherTurnCenter = DesignToWorld(646f, 150f);
        private const float EntrySampleDesignY = 176f;
        private static readonly Vector2 LauncherFloorRest = DesignToWorld(700f, LauncherSpringTop + 3f);
        private Transform launcherFloor;
        private SpriteRenderer loadedMarbleVisual;
        public void SetReloadProgress(float progress)
        {
            float t = Mathf.Clamp01(progress);
            loadedMarbleVisual.enabled = true;
            loadedMarbleVisual.transform.position = LauncherOrigin + Vector2.up * (50f * WorldUnitsPerDesignPixel * (1f - t * t));
        }

        public void SetLauncherTravel(float designPixels)
        {
            if (launcherFloor != null)
                launcherFloor.position = LauncherFloorRest + Vector2.down * (designPixels * WorldUnitsPerDesignPixel);
        }

        public void SetLauncherLoaded(bool loaded)
        {
            if (loaded && loadedMarbleVisual != null && !loadedMarbleVisual.enabled)
                SetLauncherTravel(0f);
            if (loadedMarbleVisual != null) loadedMarbleVisual.enabled = loaded;
        }
        private readonly List<V4MarbleState> activeMarbles = new List<V4MarbleState>();
        private int reservedSplitSlots;
        private int RemainingMarbleSlots => Mathf.Clamp(settings.maximumActiveMarbles, 1, 40) - UnresolvedMarbleCount;
        private readonly List<V4Monster> monsters = new List<V4Monster>();
        private readonly System.Random random;
        private readonly System.Random monsterRandom;
        private readonly System.Random vortexDropRandom;
        private readonly System.Random drainAmmoRandom;
        private readonly System.Random splitPlacementRandom;
        private readonly List<V4BoardPeg> roundSplitPegs = new List<V4BoardPeg>();
        private bool useSplitSlots;
        private readonly Collider2D[] vortexDropOverlap = new Collider2D[1];
        private bool useMeasuredLayout;
        private CapsuleCollider2D rotatingSlash;
        private bool useCoreInstallations;
        private readonly List<V4CoreInstallation> installedCores = new List<V4CoreInstallation>(5);
        private readonly List<Collider2D> coreSlotOverlaps = new List<Collider2D>();
        internal bool CoreRestoreFailed { get; private set; }
        public int InstalledCoreCount => installedCores.Count;
        private V4ElementFeedback elementFeedback;
        private readonly HashSet<V4Monster> lightningTargets = new HashSet<V4Monster>();
        private readonly Dictionary<Transform, int> layoutSlots = new Dictionary<Transform, int>();
        private readonly List<V4BoardPeg> routeSpecials = new List<V4BoardPeg>();
        private readonly Dictionary<int, int> measuredRoutes = new Dictionary<int, int>();
        private readonly int[] measuredHeat = new int[54];
        private readonly List<int> monsterSlotIds = new List<int>();
        private readonly List<Transform> replacedMonsterSlots = new List<Transform>();
        private int peakHeat;
        private readonly int[,] chargeHeat = new int[3, 54];
        private readonly int[] chargeHeatPeaks = new int[3];
        private readonly bool[] coveredChargeBands = new bool[3];
        private readonly RaycastHit2D[] assistHits = new RaycastHit2D[12];
        // Includes the widest regular sprite as well as its collision circle.
        private const float MonsterFootprintRadius = .48f;
        private const float MonsterSpawnGap = .035f;
        private readonly System.Random recycleVortexRandom;
        private readonly List<Transform> ordinaryPegSlots = new List<Transform>();
        private const int MaximumRecycleVortices = 3;
        private const float RecycleVortexSpacingPixels = 105f;
        private readonly List<V4RecycleVortexSpin> recycleVortices = new List<V4RecycleVortexSpin>(MaximumRecycleVortices);
        private List<Transform> recycleVortexSlots = new List<Transform>(MaximumRecycleVortices);
        private readonly V4PinballSettings settings;
        private float BouncinessMultiplier => Mathf.Clamp01(settings.bouncinessMultiplier);
        private readonly BattleArtCatalog art;
        private readonly Dictionary<string, Sprite> layerSprites = new Dictionary<string, Sprite>();
        private GameObject marblePrefab;
        private bool disposed;
        private int ammo;
        private int gold;
        private int baseDamageBonus;
        private int explosionBonus;
        private int lightningBonus;
        private int burnBonus;
        private int splitBonusChildren;
        private int coinBonus;

        public Transform Root { get; private set; }
        public Bounds PlayfieldBounds => BoardBounds;
        // Capture from design Y=66 through the bottom of PinballBoardFrame at Y=1142.
        public Bounds CaptureBounds => new Bounds(DesignToWorld(379.5f, 604f),
            new Vector2(711f, 1076f) * WorldUnitsPerDesignPixel);
        public IReadOnlyList<V4MarbleState> ActiveMarbles => activeMarbles;
        public IReadOnlyList<V4Monster> Monsters => monsters;
        public int Ammo => ammo;
        public bool CanSupplyLaunch => ammo > 0;
        private int ammoCapacity = int.MaxValue;
        private int directBonus, precisionBonus, shieldBonus, focusBonus, criticalChance, criticalMultiplier;
        private readonly System.Random criticalRandom;
        internal static int AmmoCapacityFor(int starting, V4CardCollection collection) =>
            (int)Math.Min(int.MaxValue, (long)Math.Max(starting, AccountGrowth.Config.baseAmmoCapacity) +
                (collection?.GrowthBonus("SKILL_03") ?? 0));

        public void ApplyPermanentTalents(V4CardCollection collection)
        {
            if (collection == null) return;
            ammoCapacity = AmmoCapacityFor(settings.startingAmmo, collection);
            directBonus = collection.GrowthBonus("SKILL_01");
            precisionBonus = collection.GrowthBonus("SKILL_02");
            shieldBonus = collection.GrowthBonus("SKILL_04");
            if (collection.GrowthRank("TALENT_01") > 0)
            {
                criticalChance = AccountGrowth.Config.criticalChance;
                criticalMultiplier = AccountGrowth.Config.criticalMultiplier;
            }
            if (collection.GrowthRank("TALENT_02") > 0) focusBonus = AccountGrowth.Config.focusBonus;
        }
        public bool LauncherHasMarble => loadedMarbleVisual != null && loadedMarbleVisual.enabled;
        public bool IsRecycleVortexTransitioning { get; private set; }
        public int Gold => gold;
        internal bool CanRapidLaunch
        {
            get
            {
                if (disposed || !CanSupplyLaunch || RemainingMarbleSlots <= 0 ||
                    IsRecycleVortexTransitioning || AllMonstersDefeated) return false;
                foreach (var ball in activeMarbles)
                    if (ball.SplitGeneration == 0 && !ball.HasExitedLauncher) return false;
                return true;
            }
        }
        public float CardCharge => Math.Min(CardChargeRequiredUnits, runCards.ChargeUnits) /
            (float)V4RunCards.ChargeUnitsPerPoint;
        public int CardChargeRequired => Mathf.Max(1, settings.cardChargeRequired);
        private long CardChargeRequiredUnits => (long)CardChargeRequired * V4RunCards.ChargeUnitsPerPoint;
        public bool HasPendingCardReward => PendingCardRewards > 0;
        internal long PendingCardRewards => runCards.ChargeUnits / CardChargeRequiredUnits;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private int chargeShotNumber;
        internal long BattleChargeUnits { get; private set; }
#endif
        public event Action<int> AmmoChanged;
        public event Action<int> GoldChanged;
        internal const int GoldPeg = -1;
        private readonly List<(int source, int gold, int lucky, BattleLevelType kind)> pendingGold = new();

        internal bool FlushBattleGold()
        {
            while (pendingGold.Count > 0)
            {
                var award = pendingGold[0];
                if (!TryApplyGold(award.source, award.gold, award.lucky, award.kind)) return false;
                pendingGold.RemoveAt(0);
            }
            return true;
        }
        internal Func<int, int, int, BattleLevelType, bool> TryCreditGold { get; set; }
        internal bool RestartWithInitialPegs { get; set; }
        internal Func<int, bool> IsGoldClaimed { get; set; }
        internal V4GoldRewards GoldRewards { get; set; }
        internal bool EliteEncounter { get; set; }
        internal ChapterEncounter ChapterEncounter { get; set; }
        private int chapterBaseShots;
        private int resolvedChapterShots;
        private bool hasBoss;
        private V4RunCards runCards = new V4RunCards();

        public void AttachRunCards(V4RunCards cards)
        {
            if (cards != null) runCards = cards;
            runCards.SetChargeThreshold(CardChargeRequiredUnits);
        }
        private float CardAmount(string id) => runCards?.Amount(id) ?? 0f;
        private int CardPoints(string id) => Mathf.RoundToInt(CardAmount(id));
        private float HighSplitWeight => Mathf.Max(1f, CardAmount("CARD_04"));

        public void ApplyShopCardImmediate(V4ShopCard card)
        {
            if (card.id == "CARD_26") AddAmmo(Mathf.RoundToInt(card.amount));
            if (card.id == "CARD_06")
                foreach (var ball in activeMarbles) CheckSplitFrenzy(ball.Shot);
            if (card.id == "CARD_08" || card.id == "CARD_12")
                foreach (V4MarbleState state in activeMarbles)
                    if (state.CardPhysicsApplied && state.CanInteractWithBoard) ApplyPlayfieldMarbleCards(state);
        }

        internal void OnMarbleWallHit(V4MarbleState marble, Collider2D wall)
        {
            V4ShopCard effect = runCards?.Effect("CARD_10");
            if (wall == null) return;
            if (runCards.Rank("CARD_09") > 0 &&
                (wall == rotatingSlash || wall.GetComponentInParent<AutoFlipper2D>() != null))
                RecordChargeContact(marble);
            if (wall.transform.parent == Root && (wall.name == "V4OuterRim" || wall.name == "V4BowlRight"))
            {
                RecordChargeContact(marble);
                if (effect != null) marble.SetWallDamageBonus(CardPoints("CARD_10"), effect.duration);
            }
        }
        public event Action<float, int> CardChargeChanged;
        public event Action<V4Monster, float> MonsterDamaged;
        public event Action AllRequiredMonstersDefeated;
        public event Action<V4MarbleState> MarbleRetired;
        public event Action<V4MarbleState, V4BoardPeg> PegContact;
        public event Action<V4MarbleState> MonsterContact;
        public event Action<V4PegKind, int> ElementPegActivated;
        public event Action<V4MarbleState> MarbleRecovered;
        public event Action<Vector2, Vector2> BounceAssisted;

        private readonly BattleLevel generatedLevel;

        public V4PinballBoard(V4PinballSettings tuning, BattleArtCatalog visualArt, int seed)
            : this(tuning, visualArt, seed, null) { }

        public V4PinballBoard(V4PinballSettings tuning, BattleArtCatalog visualArt, int seed, BattleLevel generated)
        {
            generatedLevel = generated;
            ChapterEncounter = generated?.Encounter;
            settings = tuning ?? new V4PinballSettings();
            art = visualArt ?? Resources.Load<BattleArtCatalog>("UI/Battle/BattleArtCatalog");
            random = new System.Random(seed);
            criticalRandom = new System.Random(seed ^ 0x61C88647);
            vortexDropRandom = new System.Random(seed ^ 0x194B6D);
            drainAmmoRandom = new System.Random(seed ^ 0x49A62D);
            // Only the layout streams are reproducible. Loot, critical hits and vortex drops keep their run RNG.
            seed = generated?.LayoutSeed ?? seed;
            monsterRandom = new System.Random(seed ^ 0x37A271);
            splitPlacementRandom = new System.Random(seed ^ 0x51D505);
            recycleVortexRandom = new System.Random(~seed);
        }

        public void Build(Transform physicsParent, bool bossLevel, int? localLevel = null, int territory = 1)
            => Build(physicsParent, bossLevel, localLevel, territory, null);

        internal void Build(Transform physicsParent, bool bossLevel, int? localLevel, int territory,
            IReadOnlyList<V4CoreInstallation> cores)
        {
            runCards.SetChargeThreshold(CardChargeRequiredUnits);
            Root = new GameObject("V4FullScreenPhysicsWorld").transform;
            if (physicsParent != null)
            {
                physicsParent.GetComponent<PlayfieldPhysicsHost>()?.PrepareForWorldPhysics();
                Root.SetParent(physicsParent, true);
            }
            marblePrefab = Resources.Load<GameObject>("Prefabs/Marble");
            ammo = settings.startingAmmo;
            gold = 0;
            useCoreInstallations = cores != null;
            CreateBoardBoundaries();
            CreateLauncherChannel();
            CreateExitOpening();
            if (generatedLevel != null || settings.normalPegsOnly) CreateNormalPegPreview();
            else CreatePegLayout();
            CreateAutoFlippers();
            hasBoss = bossLevel;
            useMeasuredLayout = generatedLevel != null || settings.normalPegsOnly && localLevel.HasValue &&
                (settings.layout.useMeasuredMonsterSlots || settings.layout.placeRouteSpecials);
            if (useMeasuredLayout) LoadMeasuredLayout();
            useSplitSlots = generatedLevel != null || settings.normalPegsOnly && localLevel.HasValue;
            if (useSplitSlots) PlaceFixedSplitSlots();

            if (cores != null)
            {
                foreach (var core in cores)
                {
                    if (!IsCoreSlotClear(core.designPosition))
                    {
                        Debug.LogWarning($"[V4] Core slot {core.slot + 1} cannot be restored at {core.designPosition}.");
                        CoreRestoreFailed = true;
                        continue;
                    }
                    InstallCore(core);
                }
            }

            // A board built without run data can still be used as a peg-only physics preview.
            if (generatedLevel != null || localLevel.HasValue || !settings.normalPegsOnly)
                CreateMonsters(localLevel ?? (bossLevel ? 5 : 3), territory, bossLevel);
            if (generatedLevel != null || useMeasuredLayout && settings.layout.placeRouteSpecials) PlaceRouteSpecials();
            if (IsGoldClaimed?.Invoke(GoldPeg) == true && Root.Find("CoinPickupPeg") is Transform coin)
            {
                // Preserve the original collision shape on a fresh retry. The receipt still blocks payment.
                if (RestartWithInitialPegs && coin.GetComponentInChildren<SpriteRenderer>() is SpriteRenderer icon)
                    icon.color = new Color(1f, 1f, 1f, .45f);
                else coin.GetComponent<V4BoardPeg>()?.RestoreNormalAfterPickup();
            }
            RefreshRoundSplitSlots();
            RelocateRecycleVortex();
            if (generatedLevel != null) SelectLevelPegs(generatedLevel);
            DrawLayoutDebug();
            AmmoChanged?.Invoke(ammo);
            GoldChanged?.Invoke(gold);
            CardChargeChanged?.Invoke(CardCharge, CardChargeRequired);
        }

        public void RelocateRecycleVortex()
        {
            if (disposed || !IsBoardResolved || IsRecycleVortexTransitioning || ordinaryPegSlots.Count == 0) return;

            List<Transform> candidates = new List<Transform>(ordinaryPegSlots);
            candidates.RemoveAll(slot => !slot.gameObject.activeSelf ||
                !HasMonsterClearance(slot.position, Bumper2D.Radius) || !HasReservedCoreClearance(slot.position, Bumper2D.Radius));
            foreach (Transform oldSlot in recycleVortexSlots)
                candidates.Remove(oldSlot);
            if (candidates.Count == 0) return;

            int count = recycleVortexRandom.Next(1, MaximumRecycleVortices + 1);
            List<Transform> nextSlots = new List<Transform>(count);
            float spacing = RecycleVortexSpacingPixels * WorldUnitsPerDesignPixel;
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int other = recycleVortexRandom.Next(i + 1);
                (candidates[i], candidates[other]) = (candidates[other], candidates[i]);
            }
            // Search for the rolled count before falling back to a smaller legal layout.
            while (!TryFillRecycleVortexSlots(candidates, 0, count, spacing * spacing, nextSlots))
                count--;

            bool hasPreviousLayout = recycleVortexSlots.Count != 0;
            if (!hasPreviousLayout) SetRecycleVortexSlots(nextSlots);
            IsRecycleVortexTransitioning = true;
            recycleVortices[0].StartCoroutine(AnimateRecycleVortexRefresh(nextSlots, hasPreviousLayout));
        }

        private static bool TryFillRecycleVortexSlots(List<Transform> candidates, int start, int count,
            float spacingSquared, List<Transform> selected)
        {
            if (selected.Count == count) return true;
            int needed = count - selected.Count;
            for (int i = start; i <= candidates.Count - needed; i++)
            {
                Transform slot = candidates[i];
                bool separated = true;
                foreach (Transform previous in selected)
                {
                    if ((slot.position - previous.position).sqrMagnitude > spacingSquared) continue;
                    separated = false;
                    break;
                }
                if (!separated) continue;
                selected.Add(slot);
                if (TryFillRecycleVortexSlots(candidates, i + 1, count, spacingSquared, selected)) return true;
                selected.RemoveAt(selected.Count - 1);
            }
            return false;
        }

        private IEnumerator AnimateRecycleVortexRefresh(List<Transform> nextSlots, bool hasPreviousLayout)
        {
            if (hasPreviousLayout)
            {
                yield return AnimateRecycleVortexScale(1f, 0f, .15f);
                if (disposed) yield break;
                SetRecycleVortexSlots(nextSlots);
            }

            yield return AnimateRecycleVortexScale(0f, 1f, .32f);
            IsRecycleVortexTransitioning = false;
        }

        private IEnumerator AnimateRecycleVortexScale(float start, float end, float peakTime)
        {
            const float duration = .5f;
            const float peakScale = 1.2f;
            float startedAt = Time.time;
            for (float elapsed = 0f; elapsed < duration; elapsed = Time.time - startedAt)
            {
                float scale = elapsed < peakTime
                    ? Mathf.SmoothStep(start, peakScale, elapsed / peakTime)
                    : Mathf.SmoothStep(peakScale, end, (elapsed - peakTime) / (duration - peakTime));
                for (int i = 0; i < recycleVortexSlots.Count; i++)
                    recycleVortices[i].SetVisualScale(scale);
                do { yield return null; } while (Time.timeScale == 0f);
            }
            for (int i = 0; i < recycleVortexSlots.Count; i++)
                recycleVortices[i].SetVisualScale(end);
        }

        private void SetRecycleVortexSlots(List<Transform> nextSlots)
        {
            foreach (Transform previous in recycleVortexSlots)
                previous.gameObject.SetActive(true);

            for (int i = 0; i < nextSlots.Count; i++)
            {
                Transform slot = nextSlots[i];
                slot.gameObject.SetActive(false);
                if (i == recycleVortices.Count)
                {
                    string name = i == 0 ? "MarbleRecycleVortex" : $"MarbleRecycleVortex_{i + 1:00}";
                    Transform peg = CreatePeg(name, slot.position, V4PegKind.Recycle, "60_MarbleRecycleVortexIcon");
                    recycleVortices.Add(peg.GetComponentInChildren<V4RecycleVortexSpin>());
                }
                V4RecycleVortexSpin vortex = recycleVortices[i];
                Transform vortexRoot = vortex.transform.parent;
                vortexRoot.position = slot.position;
                vortex.SetVisualScale(0f);
                vortexRoot.gameObject.SetActive(true);
            }

            for (int i = nextSlots.Count; i < recycleVortices.Count; i++)
                recycleVortices[i].transform.parent.gameObject.SetActive(false);
            recycleVortexSlots = nextSlots;
        }

        private static string CoreLayer(V4PegKind kind) => kind switch
        {
            V4PegKind.Explosion => "31_ExplosionPegIcon",
            V4PegKind.Burn => "32_BurnPegIcon",
            V4PegKind.Lightning => "33_LightningPegIcon",
            V4PegKind.CardCharge => "34_CardChargePegIcon",
            _ => null
        };

        internal static bool IsCoreType(V4PegKind kind) => CoreLayer(kind) != null;

        public bool TryInstallOpeningCore(V4PegKind kind)
        {
            if (!TrySelectCoreSlot(kind, out var installation)) return false;
            InstallCore(installation);
            return true;
        }

        internal bool TrySelectCoreSlot(V4PegKind kind, out V4CoreInstallation installation)
        {
            installation = default;
            if (!IsCoreType(kind) || disposed || !IsBoardResolved || CoreRestoreFailed ||
                installedCores.Count >= 5 || settings.corePegSlots == null) return false;

            int available = 0;
            for (int slot = 0; slot < Mathf.Min(5, settings.corePegSlots.Length); slot++)
            {
                bool occupied = false;
                foreach (var core in installedCores)
                    if (core.slot == slot) { occupied = true; break; }
                Vector2 position = V4PinballSettings.ResolveCorePosition(settings.corePegSlots[slot]);
                if (occupied || !IsCoreSlotClear(position)) continue;
                if (random.Next(++available) == 0)
                    installation = new V4CoreInstallation
                    {
                        slot = slot, kind = kind, designPosition = position
                    };
            }
            if (available == 0)
                Debug.LogWarning($"[V4] {installedCores.Count} core slots occupied. All remaining configured slots overlap obstacles or lie outside the protected install region.");
            return available > 0;
        }

        internal void InstallCore(V4CoreInstallation installation)
        {
            string name = $"SpecialPegSlot_{installation.slot + 1:00}";
            if (Root.Find(name) != null) return;
            string layer = CoreLayer(installation.kind);
            if (GetLayerSprite(layer) == null)
                Debug.LogWarning($"[V4] Missing {layer} for {name}; using the existing fallback peg visual.");
            var peg = CreatePeg(name, DesignToWorld(installation.designPosition.x, installation.designPosition.y),
                installation.kind, layer).GetComponent<V4BoardPeg>();
            routeSpecials.Add(peg);
            installedCores.Add(installation);
        }

        private bool IsCoreSlotClear(Vector2 design)
        {
            // Keep the full launch lane above the first peg row clear, including custom slots.
            if (design.x < 60f || design.x > 630f || design.y < 210f || design.y > 900f) return false;
            Vector2 position = DesignToWorld(design.x, design.y);
            float radius = Bumper2D.Radius + MonsterSpawnGap;
            if (rotatingSlash != null)
            {
                float sweep = Mathf.Abs(rotatingSlash.offset.x) + rotatingSlash.size.x * .5f + radius;
                if ((position - (Vector2)rotatingSlash.transform.position).sqrMagnitude <= sweep * sweep) return false;
            }

            Physics2D.SyncTransforms();
            Physics2D.OverlapCircle(position, radius, new ContactFilter2D { useTriggers = true }, coreSlotOverlaps);
            foreach (var hit in coreSlotOverlaps)
                if (hit.transform.IsChildOf(Root)) return false;
            return true;
        }

        private bool HasReservedCoreClearance(Vector2 position, float radius)
        {
            if (!useCoreInstallations) return true;
            float separation = radius + Bumper2D.Radius + MonsterSpawnGap;
            foreach (var core in installedCores)
                if ((position - DesignToWorld(core.designPosition.x, core.designPosition.y)).sqrMagnitude <= separation * separation)
                    return false;
            if (settings.corePegSlots != null)
                for (int slot = 0; slot < Mathf.Min(5, settings.corePegSlots.Length); slot++)
                {
                    Vector2 design = V4PinballSettings.ResolveCorePosition(settings.corePegSlots[slot]);
                    if ((position - DesignToWorld(design.x, design.y)).sqrMagnitude <= separation * separation)
                        return false;
                }
            return true;
        }

        public void SetInventory(int availableAmmo, int currentGold)
        {
            ammo = Mathf.Clamp(availableAmmo, 0, ammoCapacity);
            gold = Mathf.Max(0, currentGold);
            AmmoChanged?.Invoke(ammo);
            GoldChanged?.Invoke(gold);
        }

        public bool TryLaunchCharged(string marbleKind, float normalizedCharge, out V4MarbleState state)
            => TryLaunchCharged(marbleKind, normalizedCharge, out state, false);

        internal bool TryLaunchCharged(string marbleKind, float normalizedCharge, out V4MarbleState state, bool rapid)
        {
            float charge = Mathf.Clamp01(normalizedCharge);
            float speed = settings.chargeToLaunchSpeed.Evaluate(charge);
            if (!TryLaunch(marbleKind, speed, out state, rapid)) return false;
            state.ArmLauncherExit(charge, settings.debugChargeTrajectory);
            return true;
        }

        internal bool TryApplyLauncherExit(V4MarbleState state, float charge)
        {
            Rigidbody2D body = state.Marble.Body;
            // The center must clear the one-way gate and the tip of the inner rail.
            if (body.position.x > LauncherTurnCenter.x) return false;

            if (!state.CardPhysicsApplied) ApplyPlayfieldMarbleCards(state);
            float vertical = settings.chargeToExitVerticalSpeed.Evaluate(charge);
            float gravity = Mathf.Max(.01f, -Physics2D.gravity.y * body.gravityScale);
            float drop = Mathf.Max(.1f, body.position.y - DesignToWorld(0f, EntrySampleDesignY).y);
            float flightTime = (vertical + Mathf.Sqrt(vertical * vertical + 2f * gravity * drop)) / gravity;
            float targetX = DesignToWorld(Mathf.Lerp(27f, 667f, Mathf.Clamp01(settings.chargeToEntryX.Evaluate(charge))), 0f).x;
            float horizontal = Mathf.Min(0f, (targetX - body.position.x) / flightTime);
            state.Marble.CompleteLauncherHandoff(new Vector2(horizontal, vertical));
            return true;
        }

        internal static float EntrySampleY => DesignToWorld(0f, EntrySampleDesignY).y;
        internal static string GetEntryRegion(float worldX)
        {
            float fraction = Mathf.InverseLerp(DesignToWorld(27f, 0f).x, DesignToWorld(667f, 0f).x, worldX);
            return fraction < 1f / 3f ? "Left" : fraction < 2f / 3f ? "Middle" : "Right";
        }

        public bool TryLaunch(string marbleKind, float impulse, out V4MarbleState state)
            => TryLaunch(marbleKind, impulse, out state, false);

        private bool TryLaunch(string marbleKind, float impulse, out V4MarbleState state, bool rapid)
        {
            state = null;
            if (disposed || !CanSupplyLaunch || RemainingMarbleSlots <= 0 ||
                (rapid ? !CanRapidLaunch : UnresolvedMarbleCount != 0))
            {
                Debug.LogWarning($"[V4Launch] TryLaunch denied. disposed={disposed}, ammo={ammo}, active={activeMarbles.Count}/{settings.maximumActiveMarbles}.");
                return false;
            }
            Vector2 launchPosition = loadedMarbleVisual.transform.position;
            state = SpawnMarble(marbleKind, launchPosition, Vector2.up * impulse);
            if (state == null)
            {
                Debug.LogError("[V4Launch] SpawnMarble returned null; no ammo consumed.");
            }
            else
            {
                ammo--;
                state.Marble.ConfigureLauncherGuide(LauncherTurnCenter, LauncherOrigin.x - LauncherTurnCenter.x, LauncherTurnCenter.x);
                SetLauncherLoaded(false);
                if (ChapterEncounter != null) chapterBaseShots++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                state.Shot.Number = ++chargeShotNumber;
#endif
                BeginCardShot(state);
                AmmoChanged?.Invoke(ammo);
                Debug.Log($"[V4Launch] Rigidbody marble created with impulse {impulse:0.00}.");
            }
            return state != null;
        }

        public void ApplyCard(V4CardId card)
        {
            switch (card)
            {
                case V4CardId.Attack: baseDamageBonus++; break;
                case V4CardId.Explosion: explosionBonus += 2; break;
                case V4CardId.Burn: burnBonus++; break;
                case V4CardId.Lightning: lightningBonus += 2; break;
                case V4CardId.Split: splitBonusChildren++; break;
                case V4CardId.Ammo: AddAmmo(settings.ammunitionCardAmount); break;
                case V4CardId.Coin: coinBonus += settings.coinCardBonus; break;
            }
        }

        internal void TryAssistBounce(V4MarbleState state, V4BoardPeg source, Vector2 contact)
        {
            V4LayoutSettings layout = settings.layout;
            if (!layout.bounceAssist || Time.time < state.NextBounceAssistTime ||
                (!state.HasExitedLauncher && state.SplitGeneration == 0)) return;

            Rigidbody2D body = state.Marble.Body;
            Vector2 origin = body.position;
            if (origin.y > EntrySampleY) return;
            Vector2 original = body.linearVelocity;
            float speed = original.magnitude;
            if (speed < 1.5f) return;
            Vector2 direction = original / speed;
            Vector2 outward = (origin - contact).normalized;
            if (Vector2.Dot(direction, outward) < .12f) return;

            float radius = state.GetComponent<CircleCollider2D>().radius * .90f;
            float maxAngle = Mathf.Clamp(layout.maximumAssistDegrees, 0f, 8f);
            float bestScore = float.NegativeInfinity;
            Vector2 bestDirection = direction;
            int livingCount = 0;
            foreach (V4Monster monster in monsters)
                if (monster != null && !monster.IsDefeated) livingCount++;
            if (livingCount == 0 || maxAngle <= 0f) return;

            foreach (V4Monster monster in monsters)
            {
                if (monster == null || monster.IsDefeated) continue;
                float priority = -.20f;
                if (livingCount == 1) priority += .15f;
                ConsiderAssistTarget(monster.transform, priority, body, source.transform,
                    direction, outward, radius, maxAngle, ref bestScore, ref bestDirection);
            }
            foreach (V4BoardPeg special in routeSpecials)
            {
                if (!special.isActiveAndEnabled || special.Kind == V4PegKind.Normal ||
                    (special.Kind == V4PegKind.Split && !special.SplitAvailable)) continue;
                ConsiderAssistTarget(special.transform, .42f, body, source.transform,
                    direction, outward, radius, maxAngle, ref bestScore, ref bestDirection);
            }

            if (float.IsNegativeInfinity(bestScore)) return;
            Vector2 assisted = bestDirection * speed;
            body.linearVelocity = assisted;
            state.NextBounceAssistTime = Time.time + Mathf.Max(.05f, layout.assistCooldown) *
                Mathf.Max(1f, activeMarbles.Count / 6f);
            BounceAssisted?.Invoke(original, assisted);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (layout.debugBounceAssist)
            {
                Debug.DrawLine(origin, origin + direction * .7f, Color.red, 2f);
                Debug.DrawLine(origin, origin + bestDirection * .7f, Color.green, 2f);
            }
#endif
        }

        private void ConsiderAssistTarget(Transform target, float priority, Rigidbody2D body, Transform source,
            Vector2 direction, Vector2 outward, float radius, float maxAngle, ref float bestScore, ref Vector2 bestDirection)
        {
            Vector2 offset = (Vector2)target.position - body.position;
            float distance = offset.magnitude;
            if (distance < .15f || distance > settings.layout.assistRadius) return;
            float angle = Vector2.SignedAngle(direction, offset);
            float angleLimit = Mathf.Clamp(settings.layout.assistSearchAngle, .1f, 25f);
            if (Mathf.Abs(angle) > angleLimit || Mathf.Abs(angle) < .1f) return;
            float score = priority - Mathf.Abs(angle) / angleLimit - distance / settings.layout.assistRadius;
            if (score <= bestScore) return;

            Vector2 rotated = Quaternion.Euler(0f, 0f, Mathf.Clamp(angle, -maxAngle, maxAngle)) * direction;
            if (Vector2.Dot(rotated, outward) < .12f ||
                !HasClearAssistPath(body, source, target, offset / distance, distance, radius) ||
                !HasClearAssistPath(body, source, target, rotated, Mathf.Min(distance, .45f), radius))
                return;

            bestScore = score;
            bestDirection = rotated;
        }

        private bool HasClearAssistPath(Rigidbody2D body, Transform source, Transform target,
            Vector2 direction, float distance, float radius)
        {
            ContactFilter2D filter = new ContactFilter2D { useTriggers = false };
            int count = Physics2D.CircleCast(body.position, radius, direction, filter, assistHits, distance);
            if (count == assistHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = assistHits[i].collider;
                if (hit.attachedRigidbody == body || hit.transform == source || hit.transform == target) continue;
                return false;
            }
            return true;
        }

        public void HandlePegHit(V4MarbleState marble, V4BoardPeg peg)
        {
            if (marble == null || peg == null || disposed || !marble.CanInteractWithBoard ||
                (peg.Kind == V4PegKind.Split && !peg.SplitAvailable)) return;
            RecordChargeContact(marble);
            PegContact?.Invoke(marble, peg);
            switch (peg.Kind)
            {
                case V4PegKind.Normal:
                    V4ShopCard spring = runCards?.Effect("CARD_07");
                    if (spring != null) marble.BoostBounciness(CardAmount("CARD_07"), spring.duration);
                    break;
                case V4PegKind.Explosion:
                case V4PegKind.Burn:
                case V4PegKind.Lightning:
                    TriggerElementPeg(peg, marble.Shot);
                    break;
                case V4PegKind.CardCharge:
                    long units = Math.Max(0L, settings.greenPegChargeUnits +
                        (long)CardPoints("CARD_30") * V4RunCards.ChargeUnitsPerPoint);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    marble.Shot.GreenContacts++;
                    marble.Shot.GreenUnits += units;
#endif
                    AddCardChargeUnits(units);
                    break;
                case V4PegKind.Split:
                    SplitMarble(marble, peg);
                    break;
                case V4PegKind.Recycle:
                    if (activeMarbles.Contains(marble) &&
                        !marble.TryEnterVortex(peg.transform.position, settings.vortexRecovery))
                        RecycleMarble(marble);
                    break;
                case V4PegKind.AmmoPickup:
                    peg.RestoreNormalAfterPickup();
                    AddAmmo(1);
                    break;
                case V4PegKind.Coin:
                    peg.RestoreNormalAfterPickup();
                    GoldRewards ??= BattleProgression.Load().goldRewards;
                    AddGold(GoldPeg, GoldRewards.RollPeg(random) + coinBonus + CardPoints("CARD_28"));
                    break;
            }
        }

        public void HandleMonsterHit(V4MarbleState marble, V4Monster monster)
        {
            if (marble == null || monster == null || monster.IsDefeated || disposed || !marble.TrySpendMonsterHitPoint()) return;
            MonsterContact?.Invoke(marble);
            ApplyMarbleCardHit(marble, monster);
            if (marble.RemainingHitPoints == 0) RecycleMarble(marble);
        }

        private void TriggerElementPeg(V4BoardPeg peg, V4Shot shot)
        {
            if (elementFeedback == null)
                elementFeedback = Root.gameObject.AddComponent<V4ElementFeedback>();
            Vector2 center = peg.transform.position;
            int hits = 0;
            switch (peg.Kind)
            {
                case V4PegKind.Explosion:
                    hits = ExplodeAt(center);
                    break;
                case V4PegKind.Lightning:
                    hits = StrikeLightning(center, shot);
                    break;
                case V4PegKind.Burn:
                    var target = FindNearestEnemy(center, 0f);
                    if (target == null) elementFeedback.Ring(center, .35f, V4ElementFeedback.Fire);
                    else
                    {
                        IgniteFromPeg(target, center);
                        hits = 1;
                    }
                    break;
            }
            ElementPegActivated?.Invoke(peg.Kind, hits);
        }

        private int ExplodeAt(Vector2 center)
        {
            elementFeedback.Explosion(center, Mathf.Max(.1f, settings.explosionRadius));
            float damage = settings.explosionDamage + explosionBonus + CardAmount("CARD_13");
            int hits = ApplyExplosionWave(center, damage, out int kills);
            ApplyExplosionCardWaves(center, kills);
            ApplyExplosionImpulse(center);
            return hits;
        }

        private int StrikeLightning(Vector2 center, V4Shot shot)
        {
            lightningTargets.Clear();
            Vector2 source = center;
            int hits = 0;
            int maximum = 1 + Mathf.Clamp(settings.lightningChainTargets, 0, monsters.Count);
            float damage = settings.lightningDamage + lightningBonus + CardPoints("CARD_22");
            for (; hits < maximum; hits++)
            {
                var target = FindNearestEnemy(source, hits == 0 ? 0f : settings.lightningChainRadius, lightningTargets);
                if (target == null) break;
                lightningTargets.Add(target);
                ApplyLightningHit(target, source, damage);
                source = target.transform.position;
            }

            V4ShopCard chain = runCards?.Effect("CARD_23");
            if (hits > 0 && chain != null)
            {
                var target = FindNearestEnemy(source, chain.radius, lightningTargets);
                if (target != null)
                {
                    ApplyLightningHit(target, source, CardAmount("CARD_23"));
                    hits++;
                }
            }
            lightningTargets.Clear();
            if (hits == 0) elementFeedback.Ring(center, .35f, V4ElementFeedback.Electric);
            ApplyLightningStorm(center, shot);
            return hits;
        }

        private V4Monster FindNearestEnemy(Vector2 source, float radius, HashSet<V4Monster> excluded = null)
        {
            float bestDistance = radius > 0f ? radius * radius : float.PositiveInfinity;
            V4Monster nearest = null;
            foreach (V4Monster enemy in monsters)
            {
                if (enemy == null || enemy.IsDefeated || (excluded != null && excluded.Contains(enemy))) continue;
                float distance = ((Vector2)enemy.transform.position - source).sqrMagnitude;
                if (distance > bestDistance || (distance == bestDistance && nearest != null)) continue;
                nearest = enemy;
                bestDistance = distance;
            }
            return nearest;
        }

        private void IgniteMonster(V4Monster monster, V4BurnSource source, int maximumLayers = 1)
        {
            monster.ApplyBurn(settings.burnDamagePerTick + burnBonus,
                settings.burnTicks + CardPoints("CARD_18"), settings.burnTickSeconds, source, maximumLayers);
        }

        internal bool TryFindVortexDrop(float radius, out Vector2 position)
        {
            position = default;
            if (disposed) return false;
            V4VortexRecoverySettings recovery = settings.vortexRecovery;
            float left = Mathf.Clamp(Mathf.Min(recovery.dropZoneX.x, recovery.dropZoneX.y), 80f, 610f);
            float right = Mathf.Clamp(Mathf.Max(recovery.dropZoneX.x, recovery.dropZoneX.y), 80f, 610f);
            float designY = Mathf.Clamp(recovery.dropZoneY, 110f, 165f);
            float checkRadius = radius + Mathf.Max(0f, recovery.clearance);
            int attempts = Mathf.Clamp(recovery.randomDropAttempts, 0, 40);
            // Include recently restored marbles when multiple return in the same frame.
            Physics2D.SyncTransforms();
            ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
            for (int i = 0; i < attempts; i++)
            {
                float x = Mathf.Lerp(left, right, (float)vortexDropRandom.NextDouble());
                position = DesignToWorld(x, designY);
                if (Physics2D.OverlapCircle(position, checkRadius, filter, vortexDropOverlap) == 0) return true;
            }

            position = DesignToWorld(Mathf.Clamp(recovery.fallbackX, 80f, 610f), designY);
            return Physics2D.OverlapCircle(position, checkRadius, filter, vortexDropOverlap) == 0;
        }

        public void RecycleMarble(V4MarbleState state)
        {
            if (state == null || !activeMarbles.Remove(state)) return;
            Marble marble = state.Marble;
            if (marble != null) marble.RetireFromV4Board();
            NotifyMarbleRetired(state);
        }

        internal void CompleteNaturalMarbleExit(V4MarbleState state)
        {
            if (disposed || !activeMarbles.Contains(state)) return;
            state.Shot.CompletedDrain = true;
            // Per marble, independent of CARD_27's first drain per shot. Credit before defeat is evaluated.
            if (drainAmmoRandom.Next(100) < settings.drainAmmoReturnPercent && ammo < ammoCapacity)
                AddAmmo(1);
            RecycleMarble(state);
        }

        public void RetireEscapedMarble(V4MarbleState state, string reason)
        {
            if (state == null || !activeMarbles.Contains(state)) return;
            MarbleRecovered?.Invoke(state);
            Debug.LogWarning($"[V4Launch] Retiring marble safely: {reason}.");
            RecycleMarble(state);
        }

        public bool HasLeftSafePlayArea(Vector2 position, float lifetime)
        {
            Bounds safetyBounds = CaptureBounds;
            safetyBounds.Expand(settings.marbleOutOfBoundsPadding * 2f);
            return !safetyBounds.Contains(position) || lifetime >= settings.marbleSafetyLifetime;
        }

        public bool HasExceededSafetyLifetime(float lifetime) => lifetime >= settings.marbleSafetyLifetime;

        // A vortex return retains the original marble here even while its body is unsimulated.
        public int UnresolvedMarbleCount => activeMarbles.Count + reservedSplitSlots;
        public bool IsBoardResolved
        {
            get
            {
                if (UnresolvedMarbleCount != 0) return false;
                foreach (V4Monster monster in monsters)
                    if (monster != null && !monster.IsDefeated && monster.IsBurning) return false;
                return true;
            }
        }
        internal void ResolveChapterShot()
        {
            if (resolvedChapterShots == chapterBaseShots || !IsBoardResolved) return;
            while (resolvedChapterShots < chapterBaseShots)
            {
                resolvedChapterShots++;
                foreach (V4Monster monster in monsters)
                    if (monster != null && !monster.IsDefeated) monster.ResolveChapterAbility(resolvedChapterShots);
            }
        }

        public bool AllMonstersDefeated
        {
            get
            {
                for (int index = 0; index < monsters.Count; index++)
                    if (monsters[index] != null && !monsters[index].IsDefeated) return false;
                return monsters.Count > 0;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            activeMarbles.Clear();
            monsters.Clear();
            ordinaryPegSlots.Clear();
            recycleVortexSlots.Clear();
            recycleVortices.Clear();
            IsRecycleVortexTransitioning = false;
            if (Root != null) UnityEngine.Object.Destroy(Root.gameObject);
            Root = null;
        }

        private V4MarbleState SpawnMarble(string kind, Vector2 position, Vector2 impulse,
            int splitGeneration = 0, int vortexReturns = 0, V4Shot shot = null)
        {
            bool isSplitChild = splitGeneration > 0;
            if (disposed || (isSplitChild ? reservedSplitSlots <= 0 : RemainingMarbleSlots <= 0)) return null;
            GameObject go = marblePrefab != null
                ? UnityEngine.Object.Instantiate(marblePrefab, position, Quaternion.identity, Root)
                : new GameObject("V4Marble");
            if (go.transform.parent == null)
            {
                go.transform.SetParent(Root);
                go.transform.position = position;
            }
            Marble marble = go.GetComponent<Marble>() ?? go.AddComponent<Marble>();
            marble.Configure(kind, impulse, false);
            var marbleMaterial = marble.GetComponent<CircleCollider2D>().sharedMaterial;
            marbleMaterial.bounciness = Mathf.Clamp01(marbleMaterial.bounciness * BouncinessMultiplier);
            marble.SettleBelowY = DesignToWorld(346f, 1142f).y;
            V4MarbleState state = go.GetComponent<V4MarbleState>() ?? go.AddComponent<V4MarbleState>();
            state.Configure(this, marble, loadedMarbleVisual, splitGeneration, vortexReturns);
            state.Shot = shot ?? new V4Shot();
            state.Shot.Remaining++;
            marble.Settled += (_, __) => OnMarbleSettled(state);
            if (isSplitChild) reservedSplitSlots--;
            activeMarbles.Add(state);
            return state;
        }

        private void OnMarbleSettled(V4MarbleState state)
        {
            if (disposed || !activeMarbles.Remove(state)) return;
            NotifyMarbleRetired(state);
        }

        private void NotifyMarbleRetired(V4MarbleState state)
        {
            var shot = state.Shot;
            if (--shot.Remaining == 0)
            {
                int drainUnits = shot.CompletedDrain ? Mathf.Max(0, settings.landingChargeUnits) : 0;
                AddCardChargeUnits(drainUnits);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.Log($"[V4CardCharge] shot={shot.Number} greenContacts={shot.GreenContacts} " +
                    $"greenUnits={shot.GreenUnits} drainUnits={drainUnits} pending={PendingCardRewards} (4 units = 1 point)");
#endif
            }
            // The progress must be banked before the screen evaluates a win or an empty magazine.
            MarbleRetired?.Invoke(state);
        }

        private void SplitMarble(V4MarbleState source, V4BoardPeg peg)
        {
            if (source.Marble == null || !source.Marble.IsActive || !activeMarbles.Contains(source) ||
                source.SplitGeneration >= settings.maximumSplitGeneration || RemainingMarbleSlots <= 0 ||
                !source.TryRecordSplit(peg)) return;

            int multiplier = peg.SplitMultiplier > 0 ? peg.SplitMultiplier : settings.RollSplitTotal(random, HighSplitWeight);
            int bonus = peg.SplitMultiplier == 2 && !peg.IsRoundSplit ? 0 : splitBonusChildren + CardPoints("CARD_01");
            int children = Mathf.Min(multiplier - 1 + bonus, RemainingMarbleSlots);
            reservedSplitSlots += children;
            int spawned = 0;
            try
            {
                Vector2 baseVelocity = source.Marble.Body.linearVelocity;
                if (baseVelocity.sqrMagnitude < .01f) baseVelocity = Vector2.up * settings.splitChildImpulse;
                float speed = Mathf.Max(settings.splitChildImpulse, baseVelocity.magnitude * .8f);
                Vector2 origin = source.Marble.Body.position;
                for (; spawned < children; spawned++)
                {
                    float angle = Mathf.Lerp(-22f, 22f, children == 1 ? .5f : (float)spawned / (children - 1));
                    Vector2 velocity = Quaternion.Euler(0f, 0f, angle) * baseVelocity.normalized * speed;
                    var child = SpawnMarble(source.Marble.Kind, origin + UnityEngine.Random.insideUnitCircle * .08f,
                        velocity, source.SplitGeneration + 1, source.VortexReturnsUsed, source.Shot);
                    if (child == null) break;
                    child.CardDamageScale = source.CardDamageScale;
                    ApplyPlayfieldMarbleCards(child);
                    CheckSplitFrenzy(source.Shot);
                }
            }
            finally
            {
                reservedSplitSlots -= children - spawned;
                if (spawned == 0) source.ClearSplitRecord(peg);
                else
                {
                    if (peg.IsRoundSplit) peg.ConsumeRoundSplit();
                }
            }
        }

        private void CreateBoardBoundaries()
        {
            PhysicsMaterial2D material = new PhysicsMaterial2D("V4BoardRimMaterial") { bounciness = .55f * BouncinessMultiplier, friction = .015f };
            // Trace the dark PinballBoardFrame stroke in the 750 × 1334 design coordinates.
            // Keep the edge radius inside the stroke and leave a gap below the recycle trigger.
            CreateEdge("V4OuterRim", new[]
            {
                DesignToWorld(252f, 1124f), DesignToWorld(224f, 1114f), DesignToWorld(202f, 1104f),
                DesignToWorld(183f, 1094f), DesignToWorld(154f, 1074f), DesignToWorld(129f, 1054f),
                DesignToWorld(110f, 1034f), DesignToWorld(93f, 1014f), DesignToWorld(79f, 994f),
                DesignToWorld(67f, 974f), DesignToWorld(57f, 954f), DesignToWorld(49f, 934f),
                DesignToWorld(42f, 914f), DesignToWorld(36f, 894f), DesignToWorld(32f, 874f),
                DesignToWorld(29f, 854f), DesignToWorld(27f, 834f), DesignToWorld(27f, 94f),
                DesignToWorld(34f, 74f), DesignToWorld(45f, 64f), DesignToWorld(66f, 57f),
                // The existing launch turn guides the marble out of the right lane.
                DesignToWorld(606f, 57f), DesignToWorld(646f, 74f), DesignToWorld(675f, 80f),
                DesignToWorld(700f, 96f), DesignToWorld(716f, 121f), DesignToWorld(722f, 150f),
                DesignToWorld(722f, 903f)
            }, material);
            CreateEdge("V4BowlRight", new[]
            {
                DesignToWorld(441f, 1124f), DesignToWorld(471f, 1114f), DesignToWorld(492f, 1104f),
                DesignToWorld(511f, 1094f), DesignToWorld(540f, 1074f), DesignToWorld(565f, 1054f),
                DesignToWorld(584f, 1034f), DesignToWorld(601f, 1014f), DesignToWorld(615f, 994f),
                DesignToWorld(627f, 974f), DesignToWorld(637f, 954f), DesignToWorld(645f, 934f),
                DesignToWorld(652f, 914f), DesignToWorld(657f, 894f), DesignToWorld(662f, 874f),
                DesignToWorld(665f, 854f), DesignToWorld(667f, 834f)
            }, material);
        }

        private void CreateLauncherChannel()
        {
            PhysicsMaterial2D material = new PhysicsMaterial2D("V4LauncherMaterial") { bounciness = .35f * BouncinessMultiplier, friction = .01f };
            CreateEdge("V4LauncherInnerRail", new[] { DesignToWorld(667f, 150f), DesignToWorld(667f, 903f) }, material);
            CreateLauncherOneWayGate(material);
            Transform exit = new GameObject("V4LauncherExitTrigger").transform;
            exit.SetParent(Root, false);
            exit.position = DesignToWorld(606f, 109f);
            BoxCollider2D trigger = exit.gameObject.AddComponent<BoxCollider2D>();
            trigger.size = new Vector2(126f, 122f) * WorldUnitsPerDesignPixel;
            trigger.isTrigger = true;
            exit.gameObject.AddComponent<V4LauncherExit>();
            launcherFloor = CreateBoxWall("V4LauncherFloor", LauncherFloorRest, new Vector2(44f, 4f) * WorldUnitsPerDesignPixel, material);
            Sprite sprite = GetLayerSprite("LauncherLoadedMarble");
            Vector2 scale = sprite != null ? Vector2.one * (sprite.pixelsPerUnit * WorldUnitsPerDesignPixel) : Vector2.one * .38f;
            loadedMarbleVisual = SpriteFactory.AddVisual(launcherFloor, sprite ?? SpriteFactory.Circle, Color.white, scale, 5);
            loadedMarbleVisual.name = "V4LoadedMarble";
            loadedMarbleVisual.transform.position = LauncherOrigin;
            SetLauncherLoaded(CanSupplyLaunch);
        }

        private void CreateLauncherOneWayGate(PhysicsMaterial2D material)
        {
            const string layerName = "LauncherOneWayGate";
            // Center the gate above the visible inner rail with a small gap.
            Transform gate = CreateBoxWall(layerName, DesignToWorld(672f, 105f),
                new Vector2(18f, 78f) * WorldUnitsPerDesignPixel, material);
            gate.GetComponent<BoxCollider2D>().usedByEffector = true;
            var effector = gate.gameObject.AddComponent<PlatformEffector2D>();
            effector.useOneWay = true;
            effector.useOneWayGrouping = true;
            effector.rotationalOffset = 90f; // Blocking face points left, into the playfield.
            effector.surfaceArc = 160f;
            Sprite sprite = GetLayerSprite(layerName);
            if (sprite != null)
                SpriteFactory.AddVisual(gate, sprite, Color.white, Vector2.one * (sprite.pixelsPerUnit * WorldUnitsPerDesignPixel), 3);
        }

        private void CreateExitOpening()
        {
            GameObject opening = new GameObject("BottomExitOpening");
            opening.transform.SetParent(Root, false);
            opening.transform.position = DesignToWorld(346f, 1099.5f);
            BoxCollider2D trigger = opening.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(164f, 35f) * WorldUnitsPerDesignPixel;
            Sprite sprite = GetLayerSprite("02_BottomExitOpening");
            Vector2 size = new Vector2(188f, 63f) * WorldUnitsPerDesignPixel;
            if (sprite != null)
            {
                SpriteFactory.AddVisual(opening.transform, sprite, Color.white,
                    Vector2.one * (sprite.pixelsPerUnit * WorldUnitsPerDesignPixel), 3);
                size = sprite.rect.size * WorldUnitsPerDesignPixel;
            }
            opening.AddComponent<V4ExitOpening>().Configure(new Bounds(opening.transform.position, size));
        }

        private void CreateNormalPegPreview()
        {
            const string normalPegLayer = "04_NormalPeg_01";
            const float layoutCenterX = 346.5f;
            const float horizontalSpread = 1.08f;
            float[] fullColumns = { 116f, 208f, 300f, 393f, 485f, 577f };
            float[] offsetColumns = { 162f, 254f, 347f, 439f, 531f };
            float[] rows = { 206f, 285f, 364f, 443f, 522f, 601f, 680f, 759f, 839f };

            // Reference positions in design pixels, using the same projection as PinballBoardFrame.
            int slot = 1;
            for (int row = 0; row < rows.Length; row++)
            {
                float[] columns = row % 2 == 0 ? fullColumns : offsetColumns;
                foreach (float x in columns)
                {
                    int slotId = slot++;
                    float spreadX = layoutCenterX + (x - layoutCenterX) * horizontalSpread;
                    Vector2 position = DesignToWorld(spreadX, rows[row]);
                    // Keep slot IDs stable for the heat map. The center seven slots are reserved for the slash.
                    if (slotId == 31) CreateRotatingSlash(position);
                    if (slotId is 25 or 26 or 30 or 31 or 32 or 36 or 37) continue;
                    Transform peg = CreatePeg($"NormalPeg_{slotId:00}", position, V4PegKind.Normal, normalPegLayer);
                    layoutSlots.Add(peg, slotId);
                }
            }

        }

        private void CreateRotatingSlash(Vector2 position)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/AutoFlippers/AutoFlipper_Left");
            Sprite sprite = prefab != null ? prefab.GetComponentInChildren<SpriteRenderer>()?.sprite : null;
            Vector2 size = (sprite != null ? sprite.rect.size : new Vector2(134f, 18f)) * WorldUnitsPerDesignPixel;
            if (sprite == null) sprite = SpriteFactory.Square;

            var slash = new GameObject("RotatingSlashPeg");
            slash.transform.SetParent(Root, false);
            Quaternion angle = Quaternion.Euler(0f, 0f, 45f);
            // Match the old peg center to the pivot at the center of the rounded tip.
            Vector2 armOffset = Vector2.left * ((size.x - size.y) * .5f);
            slash.transform.SetPositionAndRotation(position, angle);

            var body = slash.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.angularVelocity = -120f;

            rotatingSlash = slash.AddComponent<CapsuleCollider2D>();
            rotatingSlash.direction = CapsuleDirection2D.Horizontal;
            rotatingSlash.size = size;
            rotatingSlash.offset = armOffset;
            SpriteFactory.AddVisual(slash.transform, sprite, Color.white,
                size * sprite.pixelsPerUnit / sprite.rect.size, 2).transform.localPosition = armOffset;
        }

        private void CreateAutoFlippers()
        {
            CreateAutoFlipper("AutoFlipper_Left", 206f, -1f);
            CreateAutoFlipper("AutoFlipper_Right", 487f, 1f);
        }

        private void CreateAutoFlipper(string prefabName, float centerX, float slopeSign)
        {
            var prefab = Resources.Load<GameObject>($"Prefabs/AutoFlippers/{prefabName}");
            if (prefab == null)
            {
                Debug.LogError($"Missing V4 flipper prefab: {prefabName}");
                return;
            }

            float idleAngle = Mathf.Atan2(30f, 113f) * Mathf.Rad2Deg * slopeSign;
            Quaternion rotation = Quaternion.Euler(0f, 0f, idleAngle);
            Vector2 pivot = DesignToWorld(centerX, 1013f) +
                (Vector2)(rotation * Vector3.right) * (slopeSign * 58f * WorldUnitsPerDesignPixel);
            GameObject flipper = UnityEngine.Object.Instantiate(prefab, pivot, rotation, Root);
            flipper.name = prefabName;
        }

        private void CreatePegLayout()
        {
            Vector2[] centers =
            {
                new Vector2(116,278), new Vector2(208,278), new Vector2(300,278), new Vector2(485,278), new Vector2(577,278),
                new Vector2(164,352), new Vector2(256,352), new Vector2(441,352), new Vector2(533,352),
                new Vector2(116,554), new Vector2(300,554), new Vector2(393,554), new Vector2(485,554), new Vector2(577,554),
                new Vector2(116,729), new Vector2(208,729), new Vector2(300,729), new Vector2(393,729), new Vector2(577,729),
                new Vector2(164,803), new Vector2(256,803), new Vector2(349,803), new Vector2(441,803), new Vector2(533,803), new Vector2(346,960)
            };
            for (int index = 0; index < centers.Length; index++)
            {
                int slot = index + 1;
                string normalName = $"NormalPeg_{slot:00}";
                string normalLayer = $"{index + 4:00}_{normalName}";
                Vector2 position = ToBoardPosition(centers[index]);

                switch (slot)
                {
                    case 1:
                        CreatePeg("AmmoPickupPeg", position, V4PegKind.AmmoPickup, "59_AmmoPickupPegIcon", normalLayer);
                        break;
                    case 14:
                        CreatePeg("CoinPickupPeg", position, V4PegKind.Coin, "61_CoinPickupIcon", normalLayer);
                        break;
                    case 21:
                        CreatePeg("SplitMultiplier_X2", position, V4PegKind.Split, "55_SplitMultiplier_X2Text");
                        break;
                    default:
                        CreatePeg(normalName, position, V4PegKind.Normal, normalLayer);
                        break;
                }
            }

            if (!useCoreInstallations)
            {
                CreatePeg("SpecialPeg_Explosion", ToBoardPosition(new Vector2(208,554)), V4PegKind.Explosion, "31_ExplosionPegIcon");
                CreatePeg("SpecialPeg_Burn", ToBoardPosition(new Vector2(349,352)), V4PegKind.Burn, "32_BurnPegIcon");
                CreatePeg("SpecialPeg_Lightning", ToBoardPosition(new Vector2(278,393)), V4PegKind.Lightning, "33_LightningPegIcon");
            }
            CreatePeg("SpecialPeg_CardCharge", ToBoardPosition(new Vector2(729,485)), V4PegKind.CardCharge, "34_CardChargePegIcon");
        }

        private void CreateMonsters(int localLevel, int territory, bool bossLevel)
        {
            string[] resourceNames = { "ImpEnemySprite", "SlimeEnemySprite", "GhostEnemySprite" };
            string[] layerAssetNames = { "47_ImpEnemySprite", "46_SlimeEnemySprite", "48_GhostEnemySprite" };
            string[] barNames = { "49_ImpHealthBarBackground", "51_SlimeHealthBarBackground", "53_GhostHealthBarBackground" };
            Sprite fill = GetLayerSprite("52_SlimeHealthBarFill");
            V4EncounterSettings encounter = settings.encounter ?? new V4EncounterSettings();
            V4BoardPeg[] pegs = Root.GetComponentsInChildren<V4BoardPeg>();
            var lineup = ChapterEncounter?.Roll(monsterRandom);
            int total = lineup?.Count ?? encounter.GetMonsterCount(localLevel, bossLevel);
            int firstAppearance = monsterRandom.Next(resourceNames.Length);
            for (int index = 0; index < total; index++)
            {
                ChapterMonster definition = lineup?[index];
                bool boss = definition != null ? definition.kind == BattleLevelType.Boss : bossLevel && index == 0;
                int appearance = definition != null ? Mathf.Clamp(definition.appearance, 0, resourceNames.Length - 1)
                    : boss ? 0 : (firstAppearance + index) % resourceNames.Length;
                float scale = definition?.scale ?? (boss ? Mathf.Max(1f, encounter.bossScale) : 1f);
                if (boss && ChapterEncounter?.bossScaleOverride > 0f) scale = ChapterEncounter.bossScaleOverride;
                float radius = MonsterFootprintRadius * scale;
                Transform slot = FindMonsterSlot(pegs, radius, boss);
                if (slot == null)
                {
                    if (generatedLevel != null && monsters.Count > 0)
                    {
                        Debug.LogWarning($"[Level {generatedLevel.LevelId}] No more safe monster slots. Limited to {index}/{total}.");
                        break;
                    }
                    if (generatedLevel != null)
                        throw new InvalidBoardLayoutException($"[Level {generatedLevel.LevelId}] No safe monster socket for {definition?.id}.");
                    Debug.LogError($"[V4 Encounter] No room for monster {index + 1}/{total} at LV{localLevel}. Check encounter counts and Boss scale.");
                    break;
                }

                Vector2 position = slot.position;
                ordinaryPegSlots.Remove(slot);
                slot.gameObject.SetActive(false);
                replacedMonsterSlots.Add(slot);
                if (layoutSlots.TryGetValue(slot, out int slotId))
                {
                    monsterSlotIds.Add(slotId);
                    coveredChargeBands[BestChargeBand(slotId, preferUncovered: true)] = true;
                }
                if (boss)
                {
                    foreach (V4BoardPeg peg in pegs)
                    {
                        if (peg.Kind != V4PegKind.Normal || !peg.gameObject.activeSelf ||
                            HasPegClearance(peg, position, radius)) continue;
                        ordinaryPegSlots.Remove(peg.transform);
                        peg.gameObject.SetActive(false);
                        replacedMonsterSlots.Add(peg.transform);
                    }
                }

                string visualName = boss ? "V4Monster_Boss" : "V4Monster_" + resourceNames[appearance];
                GameObject go = new GameObject(definition == null ? visualName : "V4Monster_" + definition.id);
                go.transform.SetParent(Root, false);
                go.transform.position = position;
                V4Monster monster = go.AddComponent<V4Monster>();
                int health = definition == null ? encounter.GetHealth(localLevel, territory, appearance, boss)
                    : definition.health + (boss ? 0 : ChapterEncounter.healthBonus);
                if (boss && ChapterEncounter?.bossHealthOverride > 0) health = ChapterEncounter.bossHealthOverride;
                monster.Configure(GetLayerSprite(layerAssetNames[appearance]), GetLayerSprite(barNames[appearance]), fill,
                    health, scale, Color.white);
                if (definition != null) monster.ConfigureChapterMonster(definition);
                go.GetComponent<CircleCollider2D>().sharedMaterial.bounciness *= BouncinessMultiplier;
                monster.Defeated += OnMonsterDefeated;
                monster.Damaged += OnMonsterDamaged;
                monsters.Add(monster);
            }
        }

        private Transform FindMonsterSlot(V4BoardPeg[] pegs, float radius, bool boss)
        {
            int count = ordinaryPegSlots.Count;
            if (count == 0) return null;
            // Prefer roughly two peg pitches of separation, relaxing only on crowded boards.
            float preferredDistance = 150f * WorldUnitsPerDesignPixel;
            float bestSpacing = -1f;
            bool useHeat = useMeasuredLayout && settings.layout.useMeasuredMonsterSlots && peakHeat > 0;

            // Keep enemies out of the entry lane and the lower bowl. Boss slots keep both side paths open.
            // The slash fills the old center seats. Allow the Boss to use a flank slot in the same vertical band.
            bool flankBoss = boss && rotatingSlash != null;
            Vector2 upperLeft = boss ? DesignToWorld(flankBoss ? 235f : 290f, 590f) : DesignToWorld(90f, 280f);
            Vector2 lowerRight = boss ? DesignToWorld(flankBoss ? 455f : 406f, 815f) : DesignToWorld(585f, 835f);
            Transform best = null;
            float bestScore = float.NegativeInfinity;
            foreach (Transform slot in ordinaryPegSlots)
            {
                Vector2 position = slot.position;
                bool inRegion = position.x >= upperLeft.x && position.x <= lowerRight.x &&
                    position.y <= upperLeft.y && position.y >= lowerRight.y;
                // The lower inner flanks keep a full-size Boss clear of the slash sweep and the drain.
                bool lowerBossFlank = flankBoss && layoutSlots.TryGetValue(slot, out int candidateSlot) &&
                    candidateSlot is 46 or 49;
                if (!slot.gameObject.activeSelf || (!inRegion && !lowerBossFlank) ||
                    !HasMonsterClearance(position, radius) || !HasReservedCoreClearance(position, radius)) continue;

                if (rotatingSlash != null)
                {
                    float clearance = radius * V4Monster.CollisionRadius / MonsterFootprintRadius +
                        (Mathf.Abs(rotatingSlash.offset.x) + rotatingSlash.size.x * .5f) + MonsterSpawnGap;
                    if (((Vector2)rotatingSlash.transform.position - position).sqrMagnitude <= clearance * clearance)
                        continue;
                }

                bool clear = true;
                foreach (V4BoardPeg peg in pegs)
                {
                    if (peg.transform == slot || !peg.gameObject.activeSelf || (boss && peg.Kind == V4PegKind.Normal) ||
                        HasPegClearance(peg, position, radius)) continue;
                    clear = false;
                    break;
                }
                if (!clear) continue;

                float spacing = preferredDistance;
                bool sameRow = false;
                foreach (V4Monster monster in monsters)
                {
                    Vector2 other = monster.transform.position;
                    spacing = Mathf.Min(spacing, Vector2.Distance(position, other));
                    if (Mathf.Approximately(position.y, other.y)) sameRow = true;
                }
                if (spacing < bestSpacing) continue;

                // Randomize among well-spaced seats while retaining measured launch coverage.
                float score = (float)monsterRandom.NextDouble();
                if (sameRow) score -= 1f;
                if (useHeat)
                {
                    int slotId = layoutSlots[slot];
                    int band = BestChargeBand(slotId, preferUncovered: true);
                    float bandScore = ChargeHeatScore(slotId, band) * (coveredChargeBands[band] ? .45f : 1f);
                    score += .42f * HeatScore(slotId) + bandScore;
                }
                if (spacing == bestSpacing && score <= bestScore) continue;
                bestSpacing = spacing;
                bestScore = score;
                best = slot;
            }

            return best;
        }

        private static bool HasPegClearance(V4BoardPeg peg, Vector2 position, float radius)
        {
            float pegRadius = peg.Kind == V4PegKind.Normal ? 12f * WorldUnitsPerDesignPixel : Bumper2D.Radius;
            float separation = radius + pegRadius + MonsterSpawnGap;
            return ((Vector2)peg.transform.position - position).sqrMagnitude > separation * separation;
        }

        private bool HasMonsterClearance(Vector2 position, float radius)
        {
            foreach (V4Monster monster in monsters)
            {
                if (monster == null || monster.IsDefeated) continue;
                float separation = radius + MonsterFootprintRadius * monster.transform.localScale.x + MonsterSpawnGap;
                if (((Vector2)monster.transform.position - position).sqrMagnitude <= separation * separation) return false;
            }
            return true;
        }

        private void LoadMeasuredLayout()
        {
            TextAsset heat = Resources.Load<TextAsset>("Gameplay/V4ReferenceHeat");
            if (heat == null) return;
            foreach (string line in heat.text.Split('\n'))
            {
                string[] fields = line.Trim().Split(',');
                if (fields.Length != 6 || !int.TryParse(fields[0], out int from) ||
                    !int.TryParse(fields[1], out int to) || !int.TryParse(fields[2], out int count) ||
                    from < 0 || from >= measuredHeat.Length || to <= 0 || to >= measuredHeat.Length)
                    continue;
                for (int band = 0; band < 3; band++)
                {
                    if (!int.TryParse(fields[3 + band], out int bandCount)) continue;
                    chargeHeat[band, to] += bandCount;
                    chargeHeatPeaks[band] = Mathf.Max(chargeHeatPeaks[band], chargeHeat[band, to]);
                }
                measuredHeat[to] += count;
                peakHeat = Mathf.Max(peakHeat, measuredHeat[to]);
                if (from != 0) measuredRoutes[from * 64 + to] = count;
            }
        }

        private float HeatScore(int slot) => peakHeat > 0 ? Mathf.Sqrt((float)measuredHeat[slot] / peakHeat) : 0f;

        private float ChargeHeatScore(int slot, int band)
        {
            return chargeHeatPeaks[band] == 0 ? 0f : Mathf.Sqrt((float)chargeHeat[band, slot] / chargeHeatPeaks[band]);
        }

        private int BestChargeBand(int slot, bool preferUncovered)
        {
            int best = 0;
            float bestScore = -1f;
            for (int band = 0; band < 3; band++)
            {
                float score = ChargeHeatScore(slot, band);
                if (preferUncovered && coveredChargeBands[band]) score *= .45f;
                if (score <= bestScore) continue;
                bestScore = score;
                best = band;
            }
            return best;
        }

        private int RouteCount(int from, int to)
        {
            measuredRoutes.TryGetValue(from * 64 + to, out int count);
            return count;
        }

        private float RouteScore(int from, int to)
        {
            float score = RouteCount(from, to);
            for (int via = 1; via < measuredHeat.Length; via++)
            {
                if (via == from || via == to) continue;
                score += .35f * Mathf.Min(RouteCount(from, via), RouteCount(via, to));
            }
            return Mathf.Log(1f + score);
        }

        private void PlaceFixedSplitSlots()
        {
            int[] ids = settings.fixedSplitSlots;
            if (ids == null || ids.Length != 3)
                throw new InvalidOperationException("Configure three fixed split slot IDs.");
            string[] names = { "SplitFixed_Left", "SplitFixed_Center", "SplitFixed_Right" };
            Transform[] slots = new Transform[3];
            for (int i = 0; i < slots.Length; i++)
            {
                foreach (Transform slot in ordinaryPegSlots)
                {
                    if (layoutSlots[slot] != ids[i]) continue;
                    slots[i] = slot;
                    break;
                }
                if (slots[i] == null || (i > 0 && (slots[i].position.x <= slots[i - 1].position.x ||
                    !Mathf.Approximately(slots[i].position.y, slots[0].position.y))))
                    throw new InvalidOperationException("Fixed split slots must be distinct, on one row, ordered left to right.");
            }

            for (int i = 0; i < slots.Length; i++)
                InstallSplitSlot(slots[i], names[i], 2, false);
        }

        public void RefreshRoundSplitSlots()
        {
            if (!useSplitSlots || disposed || !IsBoardResolved) return;

            var previous = new HashSet<Transform>();
            foreach (V4BoardPeg peg in roundSplitPegs)
            {
                Transform slot = peg.transform;
                previous.Add(slot);
                peg.RestoreRoundSplit();
                slot.name = $"NormalPeg_{layoutSlots[slot]:00}";
                ordinaryPegSlots.Add(slot);
                routeSpecials.Remove(peg);
            }
            roundSplitPegs.Clear();

            var candidates = new List<Transform>();
            Rect region = settings.roundSplitRegion;
            foreach (Transform slot in ordinaryPegSlots)
            {
                Vector2 position = slot.position;
                Vector2 designPosition = new Vector2(379.5f + position.x / WorldUnitsPerDesignPixel,
                    543f - position.y / WorldUnitsPerDesignPixel);
                if (!slot.gameObject.activeSelf || previous.Contains(slot) ||
                    !region.Contains(designPosition) || !HasMonsterClearance(position, Bumper2D.Radius) || !HasReservedCoreClearance(position, Bumper2D.Radius))
                    continue;
                candidates.Add(slot);
            }

            int minimum = Mathf.Clamp(Mathf.Min(settings.roundSplitCount.x, settings.roundSplitCount.y), 0, 53);
            int maximum = Mathf.Clamp(Mathf.Max(settings.roundSplitCount.x, settings.roundSplitCount.y), minimum, 53);
            int count = splitPlacementRandom.Next(minimum, maximum + 1);
            for (int i = 0; i < count && candidates.Count > 0; i++)
            {
                int best = 0;
                float bestScore = float.NegativeInfinity;
                for (int candidate = 0; candidate < candidates.Count; candidate++)
                {
                    int slotId = layoutSlots[candidates[candidate]];
                    float score = HeatScore(slotId) + (float)splitPlacementRandom.NextDouble();
                    if (score <= bestScore) continue;
                    best = candidate;
                    bestScore = score;
                }
                Transform slot = candidates[best];
                candidates.RemoveAt(best);
                int multiplier = settings.RollSplitTotal(splitPlacementRandom, HighSplitWeight);
                roundSplitPegs.Add(InstallSplitSlot(slot, $"SplitRound_{i + 1:00}", multiplier, true));
            }
        }

        private V4BoardPeg InstallSplitSlot(Transform slot, string name, int multiplier, bool roundSplit)
        {
            var peg = slot.GetComponent<V4BoardPeg>();
            string layer = $"{53 + multiplier:00}_SplitMultiplier_X{multiplier}Text";
            peg.ConfigureSplitSlot(GetLayerSprite(layer), multiplier, roundSplit);
            slot.name = name;
            ordinaryPegSlots.Remove(slot);
            routeSpecials.Add(peg);
            return peg;
        }

        private void PlaceRouteSpecials()
        {
            foreach (var (kind, name, layer) in new[]
            {
                (V4PegKind.Explosion, "SpecialPeg_Explosion", "31_ExplosionPegIcon"),
                (V4PegKind.Burn, "SpecialPeg_Burn", "32_BurnPegIcon"),
                (V4PegKind.Lightning, "SpecialPeg_Lightning", "33_LightningPegIcon"),
                (V4PegKind.CardCharge, "SpecialPeg_CardCharge", "34_CardChargePegIcon"),
                (V4PegKind.Coin, "CoinPickupPeg", "61_CoinPickupIcon"),
                (V4PegKind.AmmoPickup, "AmmoPickupPeg", "59_AmmoPickupPegIcon")
            })
            {
                if (useCoreInstallations && kind is V4PegKind.Explosion or V4PegKind.Burn or V4PegKind.Lightning) continue;
                Transform slot = FindRouteSpecialSlot();
                if (slot == null) continue;
                V4BoardPeg peg = slot.GetComponent<V4BoardPeg>();
                Sprite normal = slot.GetComponentInChildren<SpriteRenderer>().sprite;
                peg.Configure(this, kind, GetLayerSprite(layer), GetPegColor(kind), normalSprite: normal);
                peg.GetComponent<CircleCollider2D>().sharedMaterial.bounciness *= BouncinessMultiplier;
                slot.name = name;
                ordinaryPegSlots.Remove(slot);
                routeSpecials.Add(peg);
            }
        }

        private Transform FindRouteSpecialSlot()
        {
            Transform best = null;
            float bestScore = float.NegativeInfinity;
            foreach (Transform slot in ordinaryPegSlots)
            {
                Vector2 position = slot.position;
                int id = layoutSlots[slot];
                // Leave the entry row and the strongest measured ordinary approach to each
                // monster available for direct attacks.
                if (!slot.gameObject.activeSelf || id <= 6 || IsReservedMonsterApproach(id) ||
                    !HasMonsterClearance(position, Bumper2D.Radius) || !HasReservedCoreClearance(position, Bumper2D.Radius)) continue;
                float spread = 1f;
                foreach (V4BoardPeg special in routeSpecials)
                    spread = Mathf.Min(spread, Vector2.Distance(special.transform.position, position) / 2.35f);
                if (spread < .46f) continue;

                float path = 0f;
                foreach (int monsterSlot in monsterSlotIds)
                    path = Mathf.Max(path, RouteScore(id, monsterSlot));
                float score = 1.35f * HeatScore(id) + .42f * path + .60f * spread;
                if (score <= bestScore) continue;
                bestScore = score;
                best = slot;
            }

            return best;
        }

        private bool IsReservedMonsterApproach(int slotId)
        {
            foreach (int monsterSlot in monsterSlotIds)
            {
                int count = RouteCount(slotId, monsterSlot);
                if (count == 0) continue;
                bool strongest = true;
                foreach (Transform ordinary in ordinaryPegSlots)
                {
                    int other = layoutSlots[ordinary];
                    if (other == slotId || other <= 6) continue;
                    int otherCount = RouteCount(other, monsterSlot);
                    if (otherCount < count || (otherCount == count && other > slotId)) continue;
                    strongest = false;
                    break;
                }
                if (strongest) return true;
            }
            return false;
        }

        private void DrawLayoutDebug()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (settings.layout.debugMonsterSlots)
            {
                foreach (Transform slot in ordinaryPegSlots) DrawSlot(slot.position, Color.gray);
                foreach (Transform slot in replacedMonsterSlots) DrawSlot(slot.position, Color.red);
                foreach (V4Monster monster in monsters) DrawSlot(monster.transform.position, Color.green);
            }
            if (settings.layout.debugHeatmap)
                foreach (var slot in layoutSlots)
                    DrawSlot(slot.Key.position, Color.Lerp(Color.blue, Color.red, HeatScore(slot.Value)));
            if (settings.layout.debugSpecialRoutes)
                foreach (V4BoardPeg special in routeSpecials)
                {
                    DrawSlot(special.transform.position, Color.yellow);
                    if (!layoutSlots.TryGetValue(special.transform, out int slotId)) continue;
                    for (int i = 0; i < monsterSlotIds.Count; i++)
                        if (RouteScore(slotId, monsterSlotIds[i]) > 0f)
                            Debug.DrawLine(special.transform.position, monsters[i].transform.position, Color.cyan, 45f);
                }
#endif
        }

        private static void DrawSlot(Vector2 position, Color color)
        {
            Debug.DrawLine(position - Vector2.right * .10f, position + Vector2.right * .10f, color, 45f);
            Debug.DrawLine(position - Vector2.up * .10f, position + Vector2.up * .10f, color, 45f);
        }

        private void OnMonsterDamaged(V4Monster monster, float amount)
        {
            if (!disposed) MonsterDamaged?.Invoke(monster, amount);
        }

        private void OnMonsterDefeated(V4Monster monster)
        {
            int enemyIndex = monsters.IndexOf(monster);
            if (disposed || enemyIndex < 0) return;
            if (IsGoldClaimed?.Invoke(enemyIndex) != true)
            {
                var kind = monster.ChapterDefinition?.kind ?? (hasBoss && enemyIndex == 0 ? BattleLevelType.Boss
                    : EliteEncounter ? BattleLevelType.Elite : BattleLevelType.Normal);
                int killGold = (GoldRewards ??= BattleProgression.Load().goldRewards)?.ForKill(kind) ?? 0;
                AddGold(enemyIndex, killGold, RollLuckyKillGold(), kind);
            }
            V4ShopCard wildfire = runCards?.Effect("CARD_19");
            if (wildfire != null && monster.IsBurning && random.NextDouble() < Mathf.Clamp01(wildfire.chance))
                foreach (V4Monster target in monsters)
                    if (target != null && target != monster && !target.IsDefeated &&
                        Vector2.Distance(monster.transform.position, target.transform.position) <= wildfire.radius)
                        IgniteMonster(target, V4BurnSource.Wildfire);

            bool allDefeated = true;
            foreach (V4Monster item in monsters)
            {
                if (item != null && !item.IsDefeated)
                {
                    allDefeated = false;
                    break;
                }
            }
            if (allDefeated) AllRequiredMonstersDefeated?.Invoke();
        }

        private Transform CreatePeg(string name, Vector2 position, V4PegKind kind, string layerAssetName, string normalLayer = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(Root, false);
            go.transform.position = position;
            V4BoardPeg peg = go.AddComponent<V4BoardPeg>();
            ConfigurePeg(peg, kind, layerAssetName, normalLayer);
            if (kind == V4PegKind.Normal) ordinaryPegSlots.Add(go.transform);
            return go.transform;
        }

        private void ConfigurePeg(V4BoardPeg peg, V4PegKind kind, string layer, string normalLayer = null)
        {
            peg.Configure(this, kind, GetLayerSprite(layer), GetPegColor(kind), normalSprite: GetLayerSprite(normalLayer));
            peg.GetComponent<CircleCollider2D>().sharedMaterial.bounciness *= BouncinessMultiplier;
        }

        private void AddAmmo(int amount)
        {
            ammo += Mathf.Clamp(amount, 0, ammoCapacity - ammo);
            AmmoChanged?.Invoke(ammo);
        }

        private void AddGold(int sourceIndex, int amount, int lucky = 0, BattleLevelType kind = BattleLevelType.Normal)
        {
            amount = Mathf.Max(0, amount);
            lucky = Mathf.Max(0, lucky);
            if (!TryApplyGold(sourceIndex, amount, lucky, kind) &&
                !pendingGold.Exists(award => award.source == sourceIndex))
                pendingGold.Add((sourceIndex, amount, lucky, kind));
        }

        private bool TryApplyGold(int source, int amount, int lucky, BattleLevelType kind)
        {
            if (IsGoldClaimed?.Invoke(source) == true) return true;
            if (TryCreditGold != null && !TryCreditGold(source, amount, lucky, kind)) return false;
            gold += amount + lucky;
            GoldChanged?.Invoke(gold);
            return true;
        }

        internal void AddCardChargeUnits(long units)
        {
            if (units <= 0) return;
            runCards.AddChargeUnits(units);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BattleChargeUnits += units;
#endif
            CardChargeChanged?.Invoke(CardCharge, CardChargeRequired);
        }

        public bool TryConsumeCardCharge()
        {
            if (!runCards.TrySpendChargeUnits(CardChargeRequiredUnits)) return false;
            CardChargeChanged?.Invoke(CardCharge, CardChargeRequired);
            return true;
        }

        private Sprite GetPegSprite(V4PegKind kind)
        {
            if (art == null) return null;
            switch (kind)
            {
                case V4PegKind.Explosion: return art.ExplosionPeg;
                case V4PegKind.Burn: return art.BurnPeg;
                case V4PegKind.Lightning: return art.LightningPeg;
                case V4PegKind.CardCharge: return art.LifestealPeg;
                default: return null;
            }
        }

        private Sprite GetLayerSprite(string layerAssetName)
        {
            if (string.IsNullOrEmpty(layerAssetName)) return null;
            if (layerSprites.TryGetValue(layerAssetName, out Sprite cached)) return cached;
            Sprite sprite = Resources.Load<Sprite>("UI/Battle/V4/Layers/" + layerAssetName);
            layerSprites[layerAssetName] = sprite;
            return sprite;
        }

        private static Vector2 ToBoardPosition(Vector2 psdPixelCenter)
        {
            const float renderLeft = 111f;
            const float renderTop = 66f;
            const float renderWidth = 537f;
            float x = ((psdPixelCenter.x - renderLeft) / renderWidth - .5f) * BoardBounds.size.x;
            float y = (.5f - (psdPixelCenter.y - renderTop) / BoardRenderHeightPixels) * BoardBounds.size.y;
            return new Vector2(x, y);
        }

        private static Color GetPegColor(V4PegKind kind)
        {
            switch (kind)
            {
                case V4PegKind.Split: return new Color(.65f, .35f, 1f);
                case V4PegKind.Recycle: return new Color(.20f, .55f, 1f);
                case V4PegKind.AmmoPickup: return new Color(.25f, .95f, .90f);
                case V4PegKind.Coin: return new Color(1f, .78f, .12f);
                default: return Color.white;
            }
        }

        private void CreateEdge(string name, Vector2[] points, PhysicsMaterial2D material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(Root, false);
            EdgeCollider2D edge = go.AddComponent<EdgeCollider2D>();
            edge.points = points;
            edge.edgeRadius = .035f;
            edge.sharedMaterial = material;
        }

        private Transform CreateBoxWall(string name, Vector2 position, Vector2 size, PhysicsMaterial2D material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(Root, false);
            go.transform.position = position;
            BoxCollider2D wall = go.AddComponent<BoxCollider2D>();
            wall.size = size;
            wall.sharedMaterial = material;
            return go.transform;
        }
    }
}
