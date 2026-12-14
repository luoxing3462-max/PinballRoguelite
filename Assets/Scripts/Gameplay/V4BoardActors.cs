using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public enum V4MarbleAttribute
    {
        None,
        Explosion,
        Burn,
        Lightning
    }

    public enum V4PegKind
    {
        Inactive,
        Normal,
        Explosion,
        Burn,
        Lightning,
        CardCharge,
        Split,
        Recycle,
        AmmoPickup,
        Coin
    }

    public enum V4CardId
    {
        Attack,
        Explosion,
        Burn,
        Lightning,
        Split,
        Ammo,
        Coin
    }

    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class V4BoardPeg : MonoBehaviour
    {
        private V4PinballBoard owner;
        private SpriteRenderer visual;

        private Sprite normalSprite;
        private PolygonCollider2D normalCollider;
        private const float HitCompressedWidth = .70f;
        private const float HitCompressedHeight = .50f;
        private const float HitReboundHeight = 1.20f;
        private Coroutine hitAnimation;
        private float lastHitTime;
        private Vector3 restingVisualScale;
        private static readonly Vector2[] NormalPegOutline =
        {
            new Vector2(-1f, 12f), new Vector2(1f, 12f), new Vector2(12f, 1f), new Vector2(12f, -1f),
            new Vector2(1f, -12f), new Vector2(-1f, -12f), new Vector2(-12f, -1f), new Vector2(-12f, 1f)
        };

        public V4PegKind Kind { get; private set; }
        public int SplitMultiplier { get; private set; }
        public bool IsRoundSplit { get; private set; }
        public bool SplitAvailable { get; private set; } = true;

        internal void ConfigureSplitSlot(Sprite sprite, int multiplier, bool roundSplit)
        {
            OnDisable();
            normalSprite = visual.sprite;
            Kind = V4PegKind.Split;
            SplitMultiplier = multiplier;
            IsRoundSplit = roundSplit;
            SplitAvailable = true;
            if (sprite == null) return;
            visual.sprite = sprite;
            SetNativeVisualSize(sprite);
        }

        internal void ConsumeRoundSplit()
        {
            SplitAvailable = false;
            normalCollider.enabled = false;
            visual.enabled = false;
        }

        internal void RestoreRoundSplit()
        {
            Kind = V4PegKind.Normal;
            SplitMultiplier = 0;
            IsRoundSplit = false;
            SplitAvailable = true;
            normalCollider.enabled = true;
            visual.enabled = true;
            visual.sprite = normalSprite;
            SetNativeVisualSize(normalSprite);
        }

        public void Configure(V4PinballBoard board, V4PegKind kind, Sprite sprite, Color fallbackColor, bool showVisual = true, Sprite normalSprite = null)
        {
            OnDisable();
            owner = board;
            Kind = kind;
            this.normalSprite = normalSprite;
            CircleCollider2D collider = GetComponent<CircleCollider2D>();
            collider.isTrigger = kind == V4PegKind.Recycle;
            collider.radius = Bumper2D.Radius;
            collider.sharedMaterial = new PhysicsMaterial2D("V4PegMaterial") { bounciness = .78f, friction = .02f };
            UseNormalPegOutline(kind == V4PegKind.Normal ? sprite : null, collider);
            visual = GetComponentInChildren<SpriteRenderer>();
            if (!showVisual)
            {
                if (visual != null) visual.enabled = false;
                return;
            }
            if (visual == null)
                visual = SpriteFactory.AddVisual(transform, sprite ?? SpriteFactory.Circle, sprite != null ? Color.white : fallbackColor,
                    Vector2.one * Bumper2D.Radius * 2f, 2);
            else
            {
                visual.sprite = sprite ?? SpriteFactory.Circle;
                visual.color = sprite != null ? Color.white : fallbackColor;
            }
            if (sprite != null) SetNativeVisualSize(sprite);
            if (kind == V4PegKind.Recycle && !visual.TryGetComponent<V4RecycleVortexSpin>(out _))
                visual.gameObject.AddComponent<V4RecycleVortexSpin>();
        }

        public void RestoreNormalAfterPickup()
        {
            Kind = V4PegKind.Normal;
            UseNormalPegOutline(normalSprite, GetComponent<CircleCollider2D>());
            if (visual == null) return;
            visual.sprite = normalSprite ?? SpriteFactory.Circle;
            visual.color = Color.white;
            SetNativeVisualSize(visual.sprite);
        }

        private void UseNormalPegOutline(Sprite sprite, CircleCollider2D circle)
        {
            bool useOutline = sprite != null;
            circle.enabled = !useOutline;
            if (!useOutline)
            {
                if (normalCollider != null) normalCollider.enabled = false;
                return;
            }

            normalCollider ??= gameObject.AddComponent<PolygonCollider2D>();
            normalCollider.sharedMaterial = circle.sharedMaterial;
            var path = new Vector2[NormalPegOutline.Length];
            Vector2 pixelScale = sprite.rect.size * (V4PinballBoard.WorldUnitsPerDesignPixel / 24f);
            for (int i = 0; i < path.Length; i++)
                path[i] = Vector2.Scale(NormalPegOutline[i], pixelScale);
            normalCollider.SetPath(0, path);
            normalCollider.enabled = true;
        }

        private void SetNativeVisualSize(Sprite sprite)
        {
            float scale = sprite.pixelsPerUnit * V4PinballBoard.WorldUnitsPerDesignPixel;
            visual.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private void PlayHitAnimation()
        {
            if (!isActiveAndEnabled || visual == null || !visual.enabled) return;
            if (hitAnimation == null) restingVisualScale = visual.transform.localScale;
            lastHitTime = Time.time;
            visual.transform.localScale = Vector3.Scale(restingVisualScale, new Vector3(HitCompressedWidth, HitCompressedHeight, 1f));
            if (hitAnimation == null) hitAnimation = StartCoroutine(AnimateHit());
        }

        private System.Collections.IEnumerator AnimateHit()
        {
            const float duration = .10f;
            const float reboundTime = .045f;
            while (Time.time - lastHitTime < duration)
            {
                do { yield return null; } while (Time.timeScale == 0f);
                float elapsed = Time.time - lastHitTime;
                float width = Mathf.SmoothStep(HitCompressedWidth, 1f, elapsed / reboundTime);
                float height = elapsed < reboundTime
                    ? Mathf.SmoothStep(HitCompressedHeight, HitReboundHeight, elapsed / reboundTime)
                    : Mathf.SmoothStep(HitReboundHeight, 1f, (elapsed - reboundTime) / (duration - reboundTime));
                visual.transform.localScale = Vector3.Scale(restingVisualScale, new Vector3(width, height, 1f));
            }
            visual.transform.localScale = restingVisualScale;
            hitAnimation = null;
        }

        private void OnDisable()
        {
            if (hitAnimation == null) return;
            StopCoroutine(hitAnimation);
            hitAnimation = null;
            if (visual != null) visual.transform.localScale = restingVisualScale;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (Kind == V4PegKind.Recycle && other.TryGetComponent<V4MarbleState>(out var marble))
                owner?.HandlePegHit(marble, this);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            V4MarbleState marble = collision.collider.GetComponent<V4MarbleState>() ?? collision.otherCollider.GetComponent<V4MarbleState>();
            if (marble == null || !marble.EnterPegContact(this)) return;
            if (Kind == V4PegKind.Normal && marble.Marble.IsActive)
            {
                PlayHitAnimation();
                if (collision.contactCount > 0)
                    owner?.TryAssistBounce(marble, this, collision.GetContact(0).point);
            }
            owner?.HandlePegHit(marble, this);
        }

        private void OnCollisionExit2D(Collision2D collision)
        {
            V4MarbleState marble = collision.collider.GetComponent<V4MarbleState>() ?? collision.otherCollider.GetComponent<V4MarbleState>();
            marble?.ExitPegContact(this);
        }
    }

    public sealed class V4RecycleVortexSpin : MonoBehaviour
    {
        private const float ClockwiseDegreesPerSecond = 120f;
        private Vector3 restingScale;

        private void Awake()
        {
            restingScale = transform.localScale;
        }

        internal void SetVisualScale(float scale)
        {
            transform.localScale = new Vector3(restingScale.x * scale, restingScale.y * scale, restingScale.z);
        }

        private void Update()
        {
            transform.Rotate(0f, 0f, -ClockwiseDegreesPerSecond * Time.deltaTime);
        }
    }

    public sealed class V4LauncherExit : MonoBehaviour
    {
        private void OnTriggerEnter2D(Collider2D other) => CheckExit(other);
        private void OnTriggerStay2D(Collider2D other) => CheckExit(other);

        private static void CheckExit(Collider2D other)
        {
            if (other.TryGetComponent<V4MarbleState>(out var state))
                state.TryExitLauncher();
        }
    }

    // One record per ammo spent, shared by all its descendants, including vortex returns.
    internal sealed class V4Shot
    {
        internal int Remaining;
        internal bool CompletedDrain, NaturalExitChecked;
        internal int LightningContacts, LightningStorms;
        internal float FrenzyEnds;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal int Number, GreenContacts;
        internal long GreenUnits;
#endif
    }

    public sealed class V4MarbleState : MonoBehaviour
    {
        private const int InitialHitPoints = 2;
        private readonly HashSet<V4BoardPeg> touchingPegs = new HashSet<V4BoardPeg>();
        private readonly HashSet<V4BoardPeg> triggeredSplitPegs = new HashSet<V4BoardPeg>();
        private readonly HashSet<int> touchedMonsters = new HashSet<int>();
        private V4PinballBoard owner;
        private Marble marble;
        private SpriteRenderer visual;
        private float lifetime;
        private bool sinkingIntoExit;
        private float? pendingLaunchCharge;
        private float springExpires;
        private PhysicsMaterial2D springMaterial;
        private float springOriginalBounciness;
        private float wallDamageExpires;
        private int wallDamageBonus;

        internal int WallDamageBonus => Time.time < wallDamageExpires ? wallDamageBonus : 0;
        internal float CardDamageScale { get; set; }
        internal float CardSizeScale { get; set; }
        internal float CardGravityScale { get; set; }
        internal bool CardPhysicsApplied { get; set; }
        internal int CardContacts { get; set; }
        internal bool HasSplitFrenzy { get; set; }
        internal bool ChildHitUsed { get; set; }
        internal bool WasCreatedBySplit { get; set; }
        internal bool ExitBounceChecked { get; set; }
        internal bool VortexHitPending { get; set; }

        private void ResetCardState()
        {
            CardDamageScale = CardSizeScale = CardGravityScale = 1f;
            CardPhysicsApplied = HasSplitFrenzy = ChildHitUsed = ExitBounceChecked = VortexHitPending = false;
            CardContacts = wallDamageBonus = 0;
            WasCreatedBySplit = SplitGeneration > 0;
        }

        internal void SetWallDamageBonus(int amount, float seconds)
        {
            wallDamageBonus = amount;
            wallDamageExpires = Time.time + Mathf.Max(0f, seconds);
        }

        internal void BoostBounciness(float amount, float seconds)
        {
            if (amount <= 0f || seconds <= 0f) return;
            if (springMaterial == null)
            {
                springMaterial = GetComponent<CircleCollider2D>().sharedMaterial;
                springOriginalBounciness = springMaterial.bounciness;
            }
            springMaterial.bounciness = Mathf.Clamp01(springOriginalBounciness + amount);
            springExpires = Time.time + seconds;
        }
        internal float NextBounceAssistTime { get; set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool traceLaunch;
        private bool traceAtBoard;
        private float debugCharge;
        private Vector2 previousTracePosition;
#endif

        public bool HasExitedLauncher { get; private set; }
        public Vector2 LauncherExitVelocity { get; private set; }

        internal void ArmLauncherExit(float charge, bool debug)
        {
            pendingLaunchCharge = charge;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            traceLaunch = debug;
            debugCharge = charge;
            previousTracePosition = marble.Body.position;
            if (traceLaunch)
                Debug.Log($"[V4Charge] {charge:P0} launch position={previousTracePosition:F3}, velocity={marble.Body.linearVelocity:F3}", this);
#endif
        }

        internal void TryExitLauncher()
        {
            if (!pendingLaunchCharge.HasValue || !CanInteractWithBoard ||
                !owner.TryApplyLauncherExit(this, pendingLaunchCharge.Value)) return;
            pendingLaunchCharge = null;
            HasExitedLauncher = true;
            LauncherExitVelocity = marble.Body.linearVelocity;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (traceLaunch)
                Debug.Log($"[V4Charge] {debugCharge:P0} exit position={marble.Body.position:F3}, velocity={LauncherExitVelocity:F3}", this);
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void FixedUpdate()
        {
            if (!traceLaunch || traceAtBoard || !marble.IsActive) return;
            Vector2 position = marble.Body.position;
            Debug.DrawLine(previousTracePosition, position, HasExitedLauncher ? Color.cyan : Color.yellow, 5f);
            float sample = V4PinballBoard.EntrySampleY;
            if (HasExitedLauncher && previousTracePosition.y > sample && position.y <= sample)
            {
                float x = Mathf.Lerp(previousTracePosition.x, position.x,
                    Mathf.InverseLerp(previousTracePosition.y, position.y, sample));
                Debug.Log($"[V4Charge] {debugCharge:P0} first region={V4PinballBoard.GetEntryRegion(x)}, x={x:F3}", this);
                traceAtBoard = true;
            }
            previousTracePosition = position;
        }
#endif

        public bool IsVortexRecycling => marble != null && marble.IsReturningFromVortex;
        public int VortexReturnsUsed { get; private set; }
        internal bool CanInteractWithBoard => !IsVortexRecycling && !sinkingIntoExit && marble != null && marble.IsActive;
        public int RemainingHitPoints { get; private set; }
        public int SplitGeneration { get; private set; }
        internal V4Shot Shot { get; set; }

        public Marble Marble => marble;

        public void Configure(V4PinballBoard board, Marble source,
            SpriteRenderer loadedVisual = null, int splitGeneration = 0, int vortexReturns = 0)
        {
            owner = board;
            marble = source;
            RemainingHitPoints = InitialHitPoints;
            SplitGeneration = splitGeneration;
            VortexReturnsUsed = vortexReturns;
            sinkingIntoExit = false;
            pendingLaunchCharge = null;
            NextBounceAssistTime = 0f;
            HasExitedLauncher = false;
            LauncherExitVelocity = Vector2.zero;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            traceLaunch = false;
            traceAtBoard = false;
#endif
            touchingPegs.Clear();
            triggeredSplitPegs.Clear();
            touchedMonsters.Clear();
            ResetCardState();
            visual = source.GetComponentInChildren<SpriteRenderer>();
            if (loadedVisual != null && visual != null)
            {
                visual.sprite = loadedVisual.sprite;
                visual.transform.localScale = loadedVisual.transform.localScale;
            }
            lifetime = 0f;
        }

        private void Update()
        {
            if (Time.timeScale == 0f) return;
            if (!CardPhysicsApplied && CanInteractWithBoard) owner.ApplyPlayfieldCardsAfterLaunch(this);
            if (springMaterial != null && Time.time >= springExpires)
            {
                springMaterial.bounciness = springOriginalBounciness;
                springMaterial = null;
            }
            if (!CanInteractWithBoard || owner == null) return;
            lifetime += Time.deltaTime;
            if (owner.HasLeftSafePlayArea(transform.position, lifetime))
                owner.RetireEscapedMarble(this, owner.HasExceededSafetyLifetime(lifetime) ? "safety lifetime elapsed" : "left board bounds");
        }

        private void OnDestroy()
        {
            // A missing exit trigger or external destroy must not leave an orphan in the active
            // list and permanently lock the next launch.
            owner?.RetireEscapedMarble(this, "marble object was destroyed");
        }

        internal bool TryEnterVortex(Vector2 center, V4VortexRecoverySettings settings)
        {
            if (VortexReturnsUsed >= Mathf.Clamp(settings.maximumReturnsPerMarble, 0, 2)) return false;
            VortexReturnsUsed++;
            marble.PauseForVortex();
            StartCoroutine(AnimateVortexReturn(center, settings));
            return true;
        }

        private System.Collections.IEnumerator AnimateVortexReturn(Vector2 center, V4VortexRecoverySettings settings)
        {
            Vector2 start = marble.Body.position;
            Vector3 restingScale = visual != null ? visual.transform.localScale : Vector3.one;
            float duration = Mathf.Max(.01f, settings.sinkSeconds);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                if (!marble.IsActive) yield break;
                float progress = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                Vector2 position = Vector2.Lerp(start, center, progress);
                transform.position = new Vector3(position.x, position.y, transform.position.z);
                if (visual != null) visual.transform.localScale = restingScale * (1f - progress);
                do { yield return null; } while (Time.timeScale == 0f);
            }

            if (visual != null) visual.enabled = false;
            if (settings.hiddenSeconds > 0f) yield return new WaitForSeconds(settings.hiddenSeconds);
            while (Time.timeScale == 0f) yield return null;
            if (!marble.IsActive) yield break;
            var collider = GetComponent<CircleCollider2D>();
            float radius = collider.radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
            if (!owner.TryFindVortexDrop(radius, out Vector2 drop))
            {
                owner.RecycleMarble(this);
                yield break;
            }

            touchingPegs.Clear();
            touchedMonsters.Clear();
            pendingLaunchCharge = null;
            HasExitedLauncher = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            traceLaunch = false;
#endif
            lifetime = 0f;
            if (visual != null)
            {
                visual.transform.localScale = restingScale;
                visual.enabled = true;
            }
            marble.ResumeAfterVortex(drop, Mathf.Max(.1f, settings.dropSpeed));
            owner.OnCardVortexReturn(this);
        }

        internal void SinkIntoExit(Bounds opening, Material sinkMaterial, MaterialPropertyBlock sinkProperties)
        {
            if (!CanInteractWithBoard || owner.TryBounceFromExit(this)) return;
            sinkingIntoExit = true;
            owner.OnNaturalMarbleExit(Shot);
            Vector2 start = marble.Body.position;
            marble.Body.simulated = false;
            marble.SettleBelowY = float.NegativeInfinity;
            if (visual != null && sinkMaterial != null)
            {
                visual.sharedMaterial = sinkMaterial;
                visual.SetPropertyBlock(sinkProperties);
            }

            Vector3 visualHalfSize = visual != null && visual.sprite != null
                ? Vector3.Scale(visual.sprite.bounds.extents, visual.transform.lossyScale)
                : Vector3.one * .19f;
            float halfMarble = Mathf.Abs(visualHalfSize.y);
            float horizontalInset = Mathf.Abs(visualHalfSize.x);
            float travelX = Mathf.Max(0f, opening.extents.x - horizontalInset);
            float targetX = Mathf.Clamp(Mathf.Lerp(start.x, opening.center.x, .25f),
                opening.center.x - travelX, opening.center.x + travelX);
            Vector2 end = new Vector2(targetX, opening.min.y - halfMarble);
            StartCoroutine(AnimateExit(start, end));
        }

        private System.Collections.IEnumerator AnimateExit(Vector2 start, Vector2 end)
        {
            const float duration = .18f;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float progress = elapsed / duration;
                // Pick up a little speed as the marble drops below the front lip.
                transform.position = Vector2.Lerp(start, end, progress * (.65f + .35f * progress));
                do { yield return null; } while (Time.timeScale == 0f);
            }

            transform.position = end;
            marble.Body.position = end;
            owner?.CompleteNaturalMarbleExit(this);
        }

        internal bool TrySpendMonsterHitPoint()
        {
            if (!CanInteractWithBoard || RemainingHitPoints <= 0) return false;
            RemainingHitPoints--;
            return true;
        }

        internal bool EnterPegContact(V4BoardPeg peg) => CanInteractWithBoard && touchingPegs.Add(peg);
        internal void ExitPegContact(V4BoardPeg peg) => touchingPegs.Remove(peg);
        internal bool TryRecordSplit(V4BoardPeg peg) => triggeredSplitPegs.Add(peg);
        internal void ClearSplitRecord(V4BoardPeg peg) => triggeredSplitPegs.Remove(peg);

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!CanInteractWithBoard) return;
            owner?.OnMarbleWallHit(this, collision.collider);
            V4Monster monster = collision.collider.GetComponent<V4Monster>() ?? collision.otherCollider.GetComponent<V4Monster>();
            if (monster == null || !touchedMonsters.Add(monster.GetInstanceID())) return;
            owner?.HandleMonsterHit(this, monster);
        }

        private void OnCollisionExit2D(Collision2D collision)
        {
            V4Monster monster = collision.collider.GetComponent<V4Monster>() ?? collision.otherCollider.GetComponent<V4Monster>();
            if (monster != null) touchedMonsters.Remove(monster.GetInstanceID());
        }
    }

    public enum V4BurnSource { Peg, Wildfire }

    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class V4Monster : MonoBehaviour
    {
        private float currentHealth;
        private int maximumHealth;
        private SpriteRenderer visual;
        private CircleCollider2D bodyCollider;
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        private static readonly Vector3 HitSquash = new Vector3(1.12f, .88f, 1f);
        private static readonly Vector3 HitRebound = new Vector3(.96f, 1.06f, 1f);
        private Coroutine hitRoutine;
        private MaterialPropertyBlock hitProperties;
        private Vector3 visualRestScale;
        private Vector3 visualRestPosition;
        private Vector3 hitOffset;
        private float hitStarted;
        private float flashEnds = float.NegativeInfinity;
        private float nextFlashTime;
        private float lastFlash;
        private Coroutine burnRoutine;
        private GameObject burnVisual;
        private bool defeated;
        private Transform healthBarRoot;
        private SpriteRenderer healthBarFill;
        private Vector3 healthBarFillBaseScale;
        private float healthBarFillWidth;
        private float displayedHealthRatio;
        private float targetHealthRatio;
        private Coroutine healthBarRoutine;
        internal const float CollisionRadius = .42f;

        public float CurrentHealth => currentHealth;
        public int MaximumHealth => maximumHealth;
        public float CurrentShield { get; private set; }
        public ChapterMonster ChapterDefinition { get; private set; }
        private int usedShieldRefreshes;

        internal void ConfigureChapterMonster(ChapterMonster definition)
        {
            ChapterDefinition = definition;
            CurrentShield = Mathf.Max(0, definition.shield);
            usedShieldRefreshes = 0;
        }

        internal void ResolveChapterAbility(int baseShots)
        {
            var definition = ChapterDefinition;
            if (defeated || definition == null || definition.shieldRefreshEveryShots <= 0 ||
                baseShots % definition.shieldRefreshEveryShots != 0 ||
                usedShieldRefreshes >= definition.maxShieldRefreshes || CurrentShield >= definition.shield) return;
            CurrentShield = definition.shield;
            usedShieldRefreshes++;
        }
        public bool IsDefeated => defeated;
        public bool IsBurning => burnRoutine != null;
        public V4BurnSource BurnSource { get; private set; }
        public int BurnLayers { get; private set; }
        internal int BurnBursts { get; set; }
        internal int LightningHits { get; set; }
        public event Action<V4Monster> Defeated;
        public event Action<V4Monster, float> Damaged;

        public void Configure(Sprite sprite, Sprite healthBarBackground, Sprite healthBarFillSprite, int health, float scale, Color fallbackColor)
        {
            maximumHealth = Mathf.Max(1, health);
            currentHealth = maximumHealth;
            defeated = false;
            transform.localScale = Vector3.one * Mathf.Max(.1f, scale);
            bodyCollider = GetComponent<CircleCollider2D>();
            bodyCollider.radius = CollisionRadius;
            bodyCollider.sharedMaterial = new PhysicsMaterial2D("V4MonsterMaterial") { bounciness = .42f, friction = .02f };
            visual = GetComponentInChildren<SpriteRenderer>();
            if (sprite != null)
            {
                float spriteScale = sprite.pixelsPerUnit * V4PinballBoard.WorldUnitsPerDesignPixel;
                if (visual == null)
                    visual = SpriteFactory.AddVisual(transform, sprite, Color.white, Vector2.one * spriteScale, 4);
                else
                {
                    visual.sprite = sprite;
                    visual.color = Color.white;
                    visual.transform.localScale = new Vector3(spriteScale, spriteScale, 1f);
                }
            }
            if (visual != null)
            {
                visualRestScale = visual.transform.localScale;
                visualRestPosition = visual.transform.localPosition;
                Material flashMaterial = Resources.Load<Material>("Shaders/V4MonsterHit");
                if (flashMaterial != null)
                {
                    visual.sharedMaterial = flashMaterial;
                    hitProperties = new MaterialPropertyBlock();
                    visual.GetPropertyBlock(hitProperties);
                }
            }
            CreateHealthBar(healthBarBackground, healthBarFillSprite);
            targetHealthRatio = displayedHealthRatio = 1f;
            SetHealthBarRatio(1f);
        }

        public float ApplyDamage(float amount, Vector2 hitDirection = default, float shieldMultiplier = 1f)
        {
            if (defeated || amount <= 0) return 0;
            float absorbed = Mathf.Min(CurrentShield, amount * shieldMultiplier);
            CurrentShield -= absorbed;
            float applied = Mathf.Min(currentHealth, amount - absorbed / shieldMultiplier);
            currentHealth -= applied;
            targetHealthRatio = (float)currentHealth / maximumHealth;
            if (healthBarRoutine == null) healthBarRoutine = StartCoroutine(AnimateHealthBar());
            if (currentHealth <= 0)
            {
                defeated = true;
                StopHitFeedback();
                bodyCollider.enabled = false;
                Defeated?.Invoke(this);
                StopBurn();
                StartCoroutine(DeathRoutine());
            }
            else
            {
                PlayHitFeedback(hitDirection);
            }
            Damaged?.Invoke(this, applied + absorbed);
            return applied + absorbed;
        }

        public void ApplyBurn(int damagePerTick, int ticks, float seconds,
            V4BurnSource source = V4BurnSource.Peg, int maximumLayers = 1)
        {
            if (defeated || damagePerTick <= 0 || ticks <= 0) return;
            bool alreadyBurning = IsBurning;
            if (alreadyBurning) StopCoroutine(burnRoutine);
            else BurnBursts = 0;
            BurnSource = source;
            if (!alreadyBurning) BurnLayers = 1;
            else if (source == V4BurnSource.Peg) BurnLayers = Mathf.Min(Mathf.Max(1, maximumLayers), BurnLayers + 1);
            burnRoutine = StartCoroutine(BurnRoutine(damagePerTick, ticks, seconds));
            if (burnVisual == null) burnVisual = V4ElementFeedback.AttachBurn(transform);
            burnVisual.SetActive(true);
        }

        private void PlayHitFeedback(Vector2 hitDirection)
        {
            if (visual == null) return;
            hitOffset = hitDirection.normalized * (4.5f * V4PinballBoard.WorldUnitsPerDesignPixel / transform.lossyScale.x);
            hitStarted = Time.time;
            if (hitStarted >= nextFlashTime)
            {
                flashEnds = hitStarted + .05f;
                nextFlashTime = hitStarted + .09f;
            }

            UpdateHitPose(0f);
            if (hitRoutine == null) hitRoutine = StartCoroutine(AnimateHit());
        }

        private System.Collections.IEnumerator AnimateHit()
        {
            while (true)
            {
                do { yield return null; } while (Time.timeScale == 0f);
                float elapsed = Time.time - hitStarted;
                if (elapsed >= .20f) break;
                UpdateHitPose(elapsed);
            }
            hitRoutine = null;
            RestoreHitPose();
        }

        private void UpdateHitPose(float elapsed)
        {
            Vector3 scale;
            if (elapsed < .07f)
                scale = Vector3.Lerp(new Vector3(1.035f, .965f, 1f), HitSquash, Mathf.SmoothStep(0f, 1f, elapsed / .07f));
            else if (elapsed < .10f)
                scale = Vector3.Lerp(HitSquash, HitRebound, Mathf.SmoothStep(0f, 1f, (elapsed - .07f) / .03f));
            else
                scale = Vector3.Lerp(HitRebound, Vector3.one, Mathf.SmoothStep(0f, 1f, (elapsed - .10f) / .10f));

            float travel = elapsed < .03f
                ? 1f - Mathf.Pow(1f - elapsed / .03f, 3f)
                : 1f - Mathf.SmoothStep(0f, 1f, (elapsed - .03f) / .17f);
            visual.transform.localScale = Vector3.Scale(visualRestScale, scale);
            visual.transform.localPosition = visualRestPosition + hitOffset * travel;
            SetFlash(Time.time < flashEnds ? .7f : 0f);
        }

        private void SetFlash(float amount)
        {
            if (hitProperties == null || amount == lastFlash) return;
            lastFlash = amount;
            hitProperties.SetFloat(HitFlashId, amount);
            visual.SetPropertyBlock(hitProperties);
        }

        private void RestoreHitPose()
        {
            if (visual == null) return;
            visual.transform.localScale = visualRestScale;
            visual.transform.localPosition = visualRestPosition;
            SetFlash(0f);
        }

        private void OnDisable() => StopHitFeedback();

        private void StopHitFeedback()
        {
            if (hitRoutine == null) return;
            StopCoroutine(hitRoutine);
            hitRoutine = null;
            RestoreHitPose();
        }

        private void StopBurn()
        {
            if (burnRoutine != null) StopCoroutine(burnRoutine);
            burnRoutine = null;
            if (burnVisual != null) burnVisual.SetActive(false);
        }

        private System.Collections.IEnumerator BurnRoutine(int damagePerTick, int ticks, float seconds)
        {
            var delay = new WaitForSeconds(Mathf.Max(.1f, seconds));
            for (int i = 0; i < ticks; i++)
            {
                yield return delay;
                while (Time.timeScale == 0f) yield return null;
                if (defeated) yield break;
                ApplyDamage((float)damagePerTick * BurnLayers);
                if (defeated) yield break;
            }
            burnRoutine = null;
            BurnLayers = 0;
            if (burnVisual != null) burnVisual.SetActive(false);
        }

        private System.Collections.IEnumerator DeathRoutine()
        {
            float elapsed = 0f;
            while (elapsed < .18f)
            {
                elapsed += Time.deltaTime;
                transform.localScale = Vector3.Lerp(transform.localScale, Vector3.zero, elapsed / .18f);
                do { yield return null; } while (Time.timeScale == 0f);
            }
            Destroy(gameObject);
        }

        private void CreateHealthBar(Sprite background, Sprite fill)
        {
            if (healthBarRoot != null) return;
            healthBarRoot = new GameObject("HealthBar").transform;
            healthBarRoot.SetParent(transform, false);

            float pixel = V4PinballBoard.WorldUnitsPerDesignPixel;
            float backgroundHeight = background != null ? background.rect.height * pixel : .12f;
            float monsterHeight = visual != null ? visual.sprite.rect.height * pixel : .84f;
            healthBarRoot.localPosition = Vector3.down * ((monsterHeight + backgroundHeight) * .5f + pixel);

            Vector2 backgroundScale = background != null
                ? Vector2.one * (background.pixelsPerUnit * pixel) : new Vector2(.86f, .12f);
            SpriteFactory.AddVisual(healthBarRoot, background ?? SpriteFactory.Circle,
                background != null ? Color.white : new Color(.12f, .09f, .16f, .92f), backgroundScale, 7);

            // The reference imp bar shows partial health. Use the full-width fill layer for every monster.
            Vector2 fillScale = fill != null
                ? Vector2.one * (fill.pixelsPerUnit * pixel) : new Vector2(.78f, .065f);
            healthBarFill = SpriteFactory.AddVisual(healthBarRoot, fill ?? SpriteFactory.Circle,
                fill != null ? Color.white : new Color(.95f, .28f, .37f, 1f), fillScale, 8);
            healthBarFillBaseScale = healthBarFill.transform.localScale;
            healthBarFillWidth = healthBarFill.sprite.bounds.size.x * fillScale.x;
        }

        private System.Collections.IEnumerator AnimateHealthBar()
        {
            while (displayedHealthRatio != targetHealthRatio)
            {
                do { yield return null; } while (Time.timeScale == 0f);
                displayedHealthRatio = Mathf.MoveTowards(displayedHealthRatio, targetHealthRatio, Time.deltaTime * 5f);
                SetHealthBarRatio(displayedHealthRatio);
            }
            healthBarRoutine = null;
        }

        private void SetHealthBarRatio(float ratio)
        {
            if (healthBarFill == null) return;
            healthBarFill.transform.localScale = new Vector3(healthBarFillBaseScale.x * ratio,
                healthBarFillBaseScale.y, healthBarFillBaseScale.z);
            healthBarFill.transform.localPosition = new Vector3(-healthBarFillWidth * .5f * (1f - ratio), 0f, -.01f);
        }
    }

    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class V4ExitOpening : MonoBehaviour
    {
        private static readonly int OpeningEllipseId = Shader.PropertyToID("_OpeningEllipse");
        private Bounds openingBounds;
        private Material sinkMaterial;
        private MaterialPropertyBlock sinkProperties;

        public void Configure(Bounds bounds)
        {
            openingBounds = bounds;
            sinkMaterial = Resources.Load<Material>("Shaders/V4MarbleExit");
            sinkProperties = new MaterialPropertyBlock();
            sinkProperties.SetVector(OpeningEllipseId, new Vector4(bounds.center.x, bounds.center.y,
                bounds.extents.x, bounds.extents.y));
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            V4MarbleState marble = other.GetComponent<V4MarbleState>();
            marble?.SinkIntoExit(openingBounds, sinkMaterial, sinkProperties);
        }
    }
}
