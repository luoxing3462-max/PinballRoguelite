using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class BattleUIV2Controller : MonoBehaviour
    {
        [SerializeField] private UIDocument _document;
        [SerializeField] private BattleArtCatalog _artCatalog;
        [SerializeField] private Font _dynamicFont;
        [SerializeField] private bool _showPhysicsPreview = true;

        private VisualElement _root;
        private VisualElement _physicsPreviewLayer;
        private VisualElement _boardBackground;
        private VisualElement _collisionDamageFeedbackLayer;
        private VisualElement _characterHealthFeedbackLayer;
        private VisualElement _defenseVolleyLayer;
        private VisualElement _enemyCharacter;
        private VisualElement _attackCountdownStepLayer;
        private VisualElement _enemyAttackIcon;
        private VisualElement _launcherSpring;
        private VisualElement _launcherCap;
        private VisualElement _launcherMarble;
        private VisualElement _playerHealthFill;
        private VisualElement _enemyHealthFill;
        private Label _playerHealthText;
        private Label _playerHealthTextOutline;
        private Label _enemyHealthText;
        private Label _enemyHealthTextOutline;
        private VisualElement _attackPreviewDigitsElement;
        private BattleDamageDigitStrip _attackPreviewDigits;
        private Button _chargeButton;
        private Button _switchMarbleButton;
        private VisualElement _currentMarbleDisplayMotion;
        private VisualElement _currentMarbleIcon;
        private VisualElement _launchButtonArtLabel;
        private bool _inputBound;
        private BattleCollisionDamageFeedback _collisionDamageFeedback;
        private BattleCharacterHealthFeedback _characterHealthFeedback;
        private int _enemyCountdownSteps;
        private int _enemyCountdownStep;
        private float _launcherChargeFraction;
        private bool _canSwitchMarbles;
        private bool _controlsDisabled;
        private bool _canLaunch;
        private bool _switchInProgress;

        private const float HealthFillFullWidth = 140f;
        private const float HealthFillAnimationSeconds = 0.3f;
        // These values are the authored spring height in BattleScreenV2.uss.  Only a transform
        // is applied to the cap and marble so UI Builder remains the source of their static layout.
        private const float LauncherSpringHeight = 33f;
        private const float LauncherReleaseSeconds = 0.10f;
        private const float ButtonPressOffsetY = 5f;
        private const float MarbleSwitchSeconds = 0.30f;
        private const float MarbleSwitchTravelPixels = 150f;
        private const float EnemyHitFlashOpacity = 0.7f;
        private const float EnemyHitFlashSeconds = 0.10f;
        private const float EnemyHitFlashCooldownSeconds = 0.06f;
        private readonly HealthFillAnimation _playerHealthAnimation = new HealthFillAnimation();
        private readonly HealthFillAnimation _enemyHealthAnimation = new HealthFillAnimation();
        private const int NoChargePointer = -1;
        private Coroutine _launcherReleaseCoroutine;
        private Coroutine _marbleSwitchCoroutine;
        private int _chargePointerId = NoChargePointer;
        private readonly List<VolleyEnemyVisual> _volleyEnemies = new List<VolleyEnemyVisual>();
        private readonly Stack<VisualElement> _defenseVolleyProjectilePool = new Stack<VisualElement>();
        private readonly List<VisualElement> _activeDefenseVolleyProjectiles = new List<VisualElement>();
        private Material _enemyFlashSilhouetteMaterial;
        private RenderTexture _enemyFlashSilhouette;
        private float _defenseVolleyAdvancePixels;
        // Keep the player side clear and use the original enemy presentation area for the
        // whole wave.  These are local coordinates in the existing 750 x 425 top artboard.
        private readonly Vector2[] _volleyEnemyPositions =
        {
            new Vector2(395f, 184f), new Vector2(510f, 146f), new Vector2(620f, 184f)
        };
        // The projectile is centered on the actual cannon muzzle, not the player character.
        // Coordinates are in the existing 750 x 425 top battle artboard.
        private static readonly Vector2 VolleyMuzzlePosition = new Vector2(205f, 158f);

        public event Action MarbleSwitchRequested;
        public event Action ChargeStarted;
        public event Action ChargeReleased;

        /// <summary>Lets V4 reuse the already-authored panel settings without duplicating panels.</summary>
        public Font DynamicFont => _dynamicFont;
        public PanelSettings PanelSettings => _document != null ? _document.panelSettings : null;

        /// <summary>V4 replaces the visible document while retaining this prefab for rollback.</summary>
        public void SetScreenVisible(bool visible)
        {
            Bind();
            if (_root != null) _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Awake()
        {
            if (_document == null) _document = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            Bind();
            ApplyStaticArtwork();
            SetPhysicsPreview(_showPhysicsPreview);
            RegisterInput();
        }

        // code-gate: semantic-boundary=enable-scoped-input-cleanup
        private void OnDisable()
        {
            UnregisterInput();
            StopHealthFillAnimation(_playerHealthAnimation);
            StopHealthFillAnimation(_enemyHealthAnimation);
            StopLauncherReleaseAnimation();
            StopMarbleSwitchAnimation();
            ApplyLauncherCompression(0f);
            ResetButtonPressVisuals();
            _collisionDamageFeedback?.Clear();
            _characterHealthFeedback?.Clear();
            ClearDefenseVolleyProjectiles();
            ClearDefenseVolleyEnemyFlashes();
        }

        private void OnDestroy()
        {
            _attackPreviewDigits?.Dispose();
            if (_enemyFlashSilhouette != null)
            {
                _enemyFlashSilhouette.Release();
                Destroy(_enemyFlashSilhouette);
            }
            if (_enemyFlashSilhouetteMaterial != null)
                Destroy(_enemyFlashSilhouetteMaterial);
        }

        // code-gate: semantic-boundary=prefab-authored-bindings
        public void ApplyPrefabBindings(UIDocument document, BattleArtCatalog artCatalog, Font dynamicFont, bool showPhysicsPreview)
        {
            _document = document;
            _artCatalog = artCatalog;
            _dynamicFont = dynamicFont;
            _showPhysicsPreview = showPhysicsPreview;
        }

        public void SetPhysicsPreview(bool visible)
        {
            _showPhysicsPreview = visible;
            if (_physicsPreviewLayer != null) _physicsPreviewLayer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// The project currently uses UGUI's StandaloneInputModule for mouse and touch. When the
        /// bridge is active, V2 stays purely visual so the matching transparent UGUI controls can
        /// receive the pointer event without a full-screen UI Toolkit panel consuming it first.
        /// </summary>
        public void SetUiToolkitInputEnabled(bool enabled)
        {
            Bind();
            if (_root == null) return;

            // Artwork layers cover the entire document.  Making every element pickable means
            // a transparent background can become the pointer target before the launch button.
            // The root capture handler owns press/release, so only real buttons participate in
            // picking; all visual layers stay transparent to input.
            _root.pickingMode = enabled ? PickingMode.Position : PickingMode.Ignore;
            _root.Query<VisualElement>().ForEach(element => element.pickingMode = PickingMode.Ignore);
            if (enabled)
            {
                if (_chargeButton != null) _chargeButton.pickingMode = PickingMode.Position;
                if (_switchMarbleButton != null) _switchMarbleButton.pickingMode = PickingMode.Position;
            }
        }

        public void SetBoardRenderTexture(RenderTexture texture)
        {
            if (_boardBackground == null || texture == null) return;
            _boardBackground.style.backgroundImage = new StyleBackground(new Background { renderTexture = texture });
        }

        /// <summary>Creates the temporary three-enemy presentation on the existing Toolkit HUD.</summary>
        public void ConfigureDefenseVolley(DefenseVolleyState state)
        {
            Bind();
            if (_defenseVolleyLayer == null || state == null) return;
            if (_enemyCharacter != null) _enemyCharacter.style.display = DisplayStyle.None;
            ClearDefenseVolleyProjectiles();
            ClearDefenseVolleyEnemyFlashes();
            _defenseVolleyLayer.Clear();
            _volleyEnemies.Clear();
            _defenseVolleyAdvancePixels = 0f;
            for (int index = 0; index < state.EnemyCount; index++)
            {
                VisualElement enemy = new VisualElement { name = $"defense-volley-enemy-{index}" };
                enemy.AddToClassList("defense-volley-enemy");
                Vector2 position = _volleyEnemyPositions[Mathf.Min(index, _volleyEnemyPositions.Length - 1)];
                enemy.style.left = position.x;
                enemy.style.top = position.y;

                // Reuse the authored Cerberus sprite for all three prototype enemies.  This is
                // intentionally a visual copy only: each card's HP remains owned by
                // DefenseVolleyState, not by a second combat implementation.
                Sprite enemySprite = _artCatalog != null ? _artCatalog.EnemyCharacter : null;
                VisualElement body = new VisualElement { name = "body", pickingMode = PickingMode.Ignore };
                body.AddToClassList("defense-volley-enemy-body");
                if (enemySprite != null)
                    body.style.backgroundImage = new StyleBackground(enemySprite);
                VisualElement hitFlash = new VisualElement { name = "hit-flash", pickingMode = PickingMode.Ignore };
                hitFlash.AddToClassList("defense-volley-enemy-hit-flash");
                RenderTexture silhouette = GetEnemyFlashSilhouette(enemySprite);
                if (silhouette != null)
                    hitFlash.style.backgroundImage = new StyleBackground(new Background { renderTexture = silhouette });
                Label health = new Label();
                health.AddToClassList("defense-volley-enemy-health");
                health.pickingMode = PickingMode.Ignore;
                enemy.Add(body);
                enemy.Add(hitFlash);
                enemy.Add(health);
                _defenseVolleyLayer.Add(enemy);
                _volleyEnemies.Add(new VolleyEnemyVisual(enemy, health, hitFlash));
            }
            UpdateDefenseVolley(state);
            SetDefenseVolleyHud(state);
        }

        /// <summary>Each completed player volley advances the surviving test wave as one unit.</summary>
        public void AdvanceDefenseVolleyEnemies()
        {
            _defenseVolleyAdvancePixels = Mathf.Min(80f, _defenseVolleyAdvancePixels + 14f);
            Translate advance = new Translate(new Length(-_defenseVolleyAdvancePixels, LengthUnit.Pixel), new Length(0f, LengthUnit.Pixel), 0f);
            foreach (VolleyEnemyVisual enemy in _volleyEnemies)
                enemy.Root.style.translate = advance;
        }

        public void UpdateDefenseVolley(DefenseVolleyState state)
        {
            if (state == null) return;
            int currentTarget = state.GetNextLivingEnemyIndex();
            for (int index = 0; index < _volleyEnemies.Count; index++)
            {
                VolleyEnemyVisual enemy = _volleyEnemies[index];
                int currentHealth = state.GetCurrentHealth(index);
                enemy.Health.text = $"{currentHealth}/{state.GetMaximumHealth(index)}";
                if (currentHealth > 0) enemy.Root.style.display = DisplayStyle.Flex;
                enemy.Root.style.opacity = currentHealth > 0 ? 1f : 0.22f;
                enemy.Root.EnableInClassList("is-defeated", currentHealth <= 0);
                enemy.Root.EnableInClassList("is-current-target", currentHealth > 0 && index == currentTarget);
                if (currentHealth <= 0 && !enemy.Root.ClassListContains("is-hidden"))
                {
                    // Preserve a short hit/death beat before removing the defeated monster from
                    // the existing combat area. The next surviving instance becomes the target
                    // in the same state update.
                    enemy.Root.AddToClassList("is-hidden");
                    enemy.Root.schedule.Execute(() => enemy.Root.style.display = DisplayStyle.None).StartingIn(180);
                }
            }
        }

        /// <summary>Flashes only the visual enemy that received settled damage.</summary>
        public void FlashDefenseVolleyEnemy(int enemyIndex)
        {
            if (enemyIndex < 0 || enemyIndex >= _volleyEnemies.Count) return;

            VolleyEnemyVisual enemy = _volleyEnemies[enemyIndex];
            if (enemy.Flash == null || enemy.Root.ClassListContains("is-hidden")) return;
            float now = Time.unscaledTime;
            if (now - enemy.LastFlashTime < EnemyHitFlashCooldownSeconds) return;

            enemy.LastFlashTime = now;
            enemy.FlashAnimation?.Pause();
            enemy.Flash.style.opacity = EnemyHitFlashOpacity;
            enemy.FlashAnimation = enemy.Flash.schedule.Execute(() =>
            {
                float elapsed = Time.unscaledTime - enemy.LastFlashTime;
                float fade = elapsed <= 0.07f ? 1f : 1f - Mathf.Clamp01((elapsed - 0.07f) / 0.03f);
                enemy.Flash.style.opacity = EnemyHitFlashOpacity * fade;
                if (elapsed < EnemyHitFlashSeconds) return;

                enemy.Flash.style.opacity = 0f;
                enemy.FlashAnimation?.Pause();
                enemy.FlashAnimation = null;
            }).Every(16);
        }

        /// <summary>
        /// Presents the relay wave as remaining enemies / total enemies. Each defeated enemy
        /// consumes a 20% health-bar segment; damage to the current target smoothly consumes
        /// that target's segment. The final defeat clears the bar for the victory state.
        /// </summary>
        public void SetDefenseVolleyHud(DefenseVolleyState state)
        {
            if (state == null) return;

            int total = Mathf.Max(1, state.EnemyCount);
            int currentTarget = state.GetNextLivingEnemyIndex();
            int living = 0;
            for (int index = 0; index < state.EnemyCount; index++)
                if (state.GetCurrentHealth(index) > 0) living++;

            string value = $"{living}/{total}";
            if (_enemyHealthText != null) _enemyHealthText.text = value;
            if (_enemyHealthTextOutline != null) _enemyHealthTextOutline.text = value;

            float fillRatio = 0f;
            if (!state.AllDefeated && currentTarget >= 0)
            {
                int defeated = total - living;
                float targetHealthRatio = (float)state.GetCurrentHealth(currentTarget) /
                                          Mathf.Max(1, state.GetMaximumHealth(currentTarget));
                float progressWithinCurrentEnemy = 1f - Mathf.Clamp01(targetHealthRatio);
                fillRatio = Mathf.Clamp01(1f - (defeated + progressWithinCurrentEnemy) * 0.20f);
            }
            AnimateHealthFillRatio(_enemyHealthFill, _enemyHealthAnimation, fillRatio);
        }

        public IEnumerator PlayDefenseVolleyShot(int targetIndex, float duration)
        {
            yield return PlayDefenseVolleyShot(() => targetIndex, duration, Vector2.zero);
        }

        /// <summary>
        /// Runs only the UI flight. The resolver is queried during flight so an in-air shell
        /// smoothly retargets the next living enemy if an earlier shell finishes a target.
        /// Damage is still resolved by GameplayScreen when this routine completes.
        /// </summary>
        public IEnumerator PlayDefenseVolleyShot(Func<int> targetIndexResolver, float duration, Vector2 targetSpread)
        {
            Bind();
            if (_defenseVolleyLayer == null || targetIndexResolver == null) yield break;

            int lastKnownTarget = targetIndexResolver.Invoke();
            if (lastKnownTarget < 0 || lastKnownTarget >= _volleyEnemies.Count) yield break;

            VisualElement projectile = AcquireDefenseVolleyProjectile();
            if (_artCatalog != null && _artCatalog.DefenseVolleyProjectile != null)
            {
                projectile.style.backgroundImage = new StyleBackground(_artCatalog.DefenseVolleyProjectile);
            }
            _defenseVolleyLayer.Add(projectile);
            Vector2 start = VolleyMuzzlePosition;
            float elapsed = 0f;
            float safeDuration = Mathf.Max(0.01f, duration);
            try
            {
                while (elapsed < safeDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float progress = Mathf.Clamp01(elapsed / safeDuration);
                    int resolvedTarget = targetIndexResolver.Invoke();
                    if (resolvedTarget >= 0 && resolvedTarget < _volleyEnemies.Count)
                        lastKnownTarget = resolvedTarget;

                    Vector2 target = _volleyEnemyPositions[Mathf.Min(lastKnownTarget, _volleyEnemyPositions.Length - 1)] +
                                     new Vector2(31f, 32f);
                    float arc = Mathf.Sin(progress * Mathf.PI);
                    projectile.style.left = Mathf.Lerp(start.x, target.x, progress) + targetSpread.x * arc;
                    projectile.style.top = Mathf.Lerp(start.y, target.y, progress) + targetSpread.y * arc;
                    yield return null;
                }
            }
            finally
            {
                ReleaseDefenseVolleyProjectile(projectile);
            }
        }

        private VisualElement AcquireDefenseVolleyProjectile()
        {
            VisualElement projectile = _defenseVolleyProjectilePool.Count > 0
                ? _defenseVolleyProjectilePool.Pop()
                : new VisualElement { name = "defense-volley-projectile", pickingMode = PickingMode.Ignore };
            projectile.AddToClassList("defense-volley-projectile");
            _activeDefenseVolleyProjectiles.Add(projectile);
            return projectile;
        }

        private void ReleaseDefenseVolleyProjectile(VisualElement projectile)
        {
            if (projectile == null) return;
            if (!_activeDefenseVolleyProjectiles.Remove(projectile)) return;
            projectile.RemoveFromHierarchy();
            _defenseVolleyProjectilePool.Push(projectile);
        }

        private void ClearDefenseVolleyProjectiles()
        {
            for (int index = _activeDefenseVolleyProjectiles.Count - 1; index >= 0; index--)
            {
                VisualElement projectile = _activeDefenseVolleyProjectiles[index];
                projectile.RemoveFromHierarchy();
                _defenseVolleyProjectilePool.Push(projectile);
            }
            _activeDefenseVolleyProjectiles.Clear();
        }

        private RenderTexture GetEnemyFlashSilhouette(Sprite sprite)
        {
            if (_enemyFlashSilhouette != null || sprite == null || sprite.texture == null) return _enemyFlashSilhouette;

            Shader shader = Resources.Load<Shader>("Shaders/BattleUiAlphaSilhouette");
            if (shader == null)
            {
                Debug.LogError("Enemy hit-flash shader was unavailable; the alpha-shaped flash cannot be created.", this);
                return null;
            }

            _enemyFlashSilhouetteMaterial = new Material(shader);
            Texture2D source = sprite.texture;
            Rect textureRect = sprite.textureRect;
            Vector4 sourceUvRect = new Vector4(textureRect.x / source.width, textureRect.y / source.height, textureRect.width / source.width, textureRect.height / source.height);
            _enemyFlashSilhouetteMaterial.SetVector("_SourceUvRect", sourceUvRect);
            _enemyFlashSilhouette = new RenderTexture(Mathf.CeilToInt(textureRect.width), Mathf.CeilToInt(textureRect.height), 0, RenderTextureFormat.ARGB32);
            _enemyFlashSilhouette.Create();
            Graphics.Blit(source, _enemyFlashSilhouette, _enemyFlashSilhouetteMaterial);
            return _enemyFlashSilhouette;
        }

        private void ClearDefenseVolleyEnemyFlashes()
        {
            foreach (VolleyEnemyVisual enemy in _volleyEnemies)
            {
                enemy.FlashAnimation?.Pause();
                enemy.FlashAnimation = null;
                if (enemy.Flash != null) enemy.Flash.style.opacity = 0f;
            }
        }

        public void SetLauncherLoadedVisual(bool visible)
        {
            Bind();
            if (_launcherMarble != null) _launcherMarble.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// Applies the existing gameplay charge percentage to the launcher art only. The spring
        /// scales from its bottom, while the cap and loaded marble retain their pixel art scale.
        /// </summary>
        public void SetLauncherCharge(float chargePercent)
        {
            Bind();
            StopLauncherReleaseAnimation();
            ApplyLauncherCompression(Mathf.Clamp01(chargePercent / 100f));
        }

        /// <summary>
        /// Starts the visual spring recovery on the release frame. Physics is intentionally not
        /// awaited: GameplayScreen launches its Rigidbody2D marble immediately after this call.
        /// </summary>
        public void BeginLauncherReleaseAnimation()
        {
            Bind();
            StopLauncherReleaseAnimation();
            if (_launcherChargeFraction <= 0.0001f)
            {
                ApplyLauncherCompression(0f);
                return;
            }

            _launcherReleaseCoroutine = StartCoroutine(AnimateLauncherRelease(_launcherChargeFraction));
        }

        private System.Collections.IEnumerator AnimateLauncherRelease(float startCharge)
        {
            if (startCharge <= 0.0001f)
            {
                ApplyLauncherCompression(0f);
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < LauncherReleaseSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(elapsed / LauncherReleaseSeconds);
                float eased = 1f - Mathf.Pow(1f - progress, 3f);
                // A small overshoot keeps the 0.10s recovery snappy without affecting physics.
                float overshoot = Mathf.Sin(progress * Mathf.PI) * 0.06f;
                ApplyLauncherCompression(Mathf.Lerp(startCharge, 0f, eased) - overshoot);
                yield return null;
            }

            ApplyLauncherCompression(0f);
            _launcherReleaseCoroutine = null;
        }

        public void ConfigureMarbleControls(MarbleDefinition current, MarbleDefinition alternate, bool canSwitch)
        {
            _canSwitchMarbles = canSwitch && current != null && alternate != null && current.Id != alternate.Id;
            SetCurrentMarbleIcon(current != null ? current.Id : MarbleCatalog.Normal);
            RefreshBottomControlAvailability();
        }

        public void SetControls(string selectedKind, bool disabled, bool canLaunch, bool canSwitch)
        {
            _controlsDisabled = disabled;
            _canLaunch = canLaunch;
            _canSwitchMarbles = canSwitch;
            if (!_switchInProgress) SetCurrentMarbleIcon(selectedKind);
            RefreshBottomControlAvailability();
        }

        /// <summary>
        /// Converts a screen-space pointer to this runtime panel and checks the authored V3
        /// launch button bounds. GameplayScreen uses this only as a fallback when a platform
        /// fails to deliver UI Toolkit's pointer callback, so the visual button never becomes
        /// an inert control.
        /// </summary>
        public bool IsPointerOverChargeButton(Vector2 screenPosition)
        {
            Bind();
            if (_chargeButton == null || !_chargeButton.enabledInHierarchy || _chargeButton.panel == null) return false;
            Vector2 panelPosition = RuntimePanelUtils.ScreenToPanel(_chargeButton.panel, screenPosition);
            return _chargeButton.worldBound.Contains(panelPosition);
        }

        public void SetChargeButtonPressed(bool pressed)
        {
            Bind();
            SetButtonPressedVisual(_chargeButton, _artCatalog != null ? _artCatalog.LaunchButtonBackground : null,
                _artCatalog != null ? _artCatalog.LaunchButtonPressedBackground : null, pressed, _launchButtonArtLabel, null);
        }

        public bool BeginMarbleSwitch(MarbleDefinition nextMarble, Action applySelection)
        {
            Bind();
            if (nextMarble == null || _switchInProgress || _controlsDisabled || !_canSwitchMarbles) return false;

            _switchInProgress = true;
            RefreshBottomControlAvailability();
            _marbleSwitchCoroutine = StartCoroutine(AnimateMarbleSwitch(nextMarble, applySelection));
            return true;
        }

        public void SetPlayerHealth(int current, int maximum)
        {
            string value = $"{current}/{maximum}";
            if (_playerHealthText != null) _playerHealthText.text = value;
            if (_playerHealthTextOutline != null) _playerHealthTextOutline.text = value;
            AnimateHealthFill(_playerHealthFill, _playerHealthAnimation, current, maximum);
        }

        public void SetEnemyHealth(int current, int maximum)
        {
            string value = $"{current}/{maximum}";
            if (_enemyHealthText != null) _enemyHealthText.text = value;
            if (_enemyHealthTextOutline != null) _enemyHealthTextOutline.text = value;
            AnimateHealthFill(_enemyHealthFill, _enemyHealthAnimation, current, maximum);
        }

        public void SetAttackPreview(int value)
        {
            _attackPreviewDigits?.SetValue(value);
        }

        /// <summary>Builds the 5/6/7-step PSD countdown for the current monster.</summary>
        public void ConfigureEnemyAttackCountdown(int totalSteps)
        {
            Bind();
            _enemyCountdownSteps = Mathf.Max(1, totalSteps);
            _enemyCountdownStep = 0;
            RebuildEnemyAttackCountdownNodes();
            SetEnemyAttackIconPosition(0f, 1f);
        }

        public System.Collections.IEnumerator AnimateEnemyAttackCountdown(int currentStep, int totalSteps)
        {
            Bind();
            if (_enemyAttackIcon == null) yield break;
            if (_enemyCountdownSteps != Mathf.Max(1, totalSteps))
                ConfigureEnemyAttackCountdown(totalSteps);

            int targetStep = Mathf.Clamp(currentStep, 0, _enemyCountdownSteps);
            float start = (float)_enemyCountdownStep / _enemyCountdownSteps;
            float end = (float)targetStep / _enemyCountdownSteps;
            if (Mathf.Approximately(start, end)) yield break;

            float elapsed = 0f;
            const float duration = .24f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float normalized = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - normalized, 3f);
                float scale = 1f + Mathf.Sin(normalized * Mathf.PI) * .12f;
                SetEnemyAttackIconPosition(Mathf.Lerp(start, end, eased), scale);
                yield return null;
            }

            _enemyCountdownStep = targetStep;
            SetEnemyAttackIconPosition(end, 1f);
        }

        public System.Collections.IEnumerator PlayEnemyAttackCountdownWarning()
        {
            Bind();
            if (_enemyAttackIcon == null || _enemyCountdownStep < _enemyCountdownSteps) yield break;

            float elapsed = 0f;
            const float duration = .28f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float normalized = Mathf.Clamp01(elapsed / duration);
                float pulse = 1f + Mathf.Sin(normalized * Mathf.PI * 5f) * .13f;
                float jitter = Mathf.Sin(normalized * Mathf.PI * 10f) * 3f;
                SetEnemyAttackIconPosition(1f, pulse, jitter);
                _enemyAttackIcon.style.opacity = normalized < .75f || Mathf.FloorToInt(normalized * 12f) % 2 == 0 ? 1f : .45f;
                yield return null;
            }

            _enemyAttackIcon.style.opacity = 1f;
            SetEnemyAttackIconPosition(1f, 1f);
        }

        public void ResetEnemyAttackCountdown()
        {
            Bind();
            _enemyCountdownStep = 0;
            if (_enemyAttackIcon == null) return;
            _enemyAttackIcon.style.opacity = 1f;
            SetEnemyAttackIconPosition(0f, 1f);
        }

        /// <summary>
        /// Displays one awarded collision above the bumper. The popup communicates the shell
        /// contribution (+1), while the real collision multiplier and later shell conversion
        /// remain owned by ScoreManager.
        /// </summary>
        public void ShowCollisionDamage(int damage, Vector2 collisionWorldPosition)
        {
            if (damage <= 0) return;
            Bind();
            _collisionDamageFeedback?.ShowText("+1", BoardLayout.WorldToArtwork(collisionWorldPosition), Color.white);
        }

        public void ShowSpecialTriggerDamage(int damage, Vector2 collisionWorldPosition, Color color)
        {
            if (damage <= 0) return;
            Bind();
            _collisionDamageFeedback?.Show(damage, BoardLayout.WorldToArtwork(collisionWorldPosition), color);
        }

        public void ShowSpecialTriggerHealing(int amount, Vector2 collisionWorldPosition)
        {
            if (amount <= 0) return;
            Bind();
            _collisionDamageFeedback?.ShowText($"+{amount}", BoardLayout.WorldToArtwork(collisionWorldPosition), GamePalette.Green);
        }

        /// <summary>Shows a signed, already-settled HP delta above the player character.</summary>
        public void ShowPlayerHealthChange(int actualDelta)
        {
            if (actualDelta == 0) return;
            Bind();
            _characterHealthFeedback?.ShowPlayerChange(actualDelta);
        }

        /// <summary>Shows a signed, already-settled HP delta above the enemy character.</summary>
        public void ShowEnemyHealthChange(int actualDelta)
        {
            if (actualDelta == 0) return;
            Bind();
            _characterHealthFeedback?.ShowEnemyChange(actualDelta);
        }

        private void Bind()
        {
            if (_root != null || _document == null) return;
            _root = _document.rootVisualElement;
            _physicsPreviewLayer = _root.Q<VisualElement>("physics-preview-layer");
            _boardBackground = _root.Q<VisualElement>("board-background");
            _collisionDamageFeedbackLayer = _root.Q<VisualElement>("collision-damage-feedback-layer");
            _characterHealthFeedbackLayer = _root.Q<VisualElement>("character-health-feedback-layer");
            _defenseVolleyLayer = _root.Q<VisualElement>("defense-volley-layer");
            _enemyCharacter = _root.Q<VisualElement>("enemy-character");
            _attackCountdownStepLayer = _root.Q<VisualElement>("attack-countdown-step-layer");
            _enemyAttackIcon = _root.Q<VisualElement>("enemy-attack-icon");
            _launcherSpring = _root.Q<VisualElement>("launcher-spring");
            _launcherCap = _root.Q<VisualElement>("launcher-cap");
            _launcherMarble = _root.Q<VisualElement>("launcher-marble");
            _playerHealthFill = _root.Q<VisualElement>("player-hp-fill");
            _enemyHealthFill = _root.Q<VisualElement>("enemy-hp-fill");
            _playerHealthText = _root.Q<Label>("player-hp-text");
            _playerHealthTextOutline = _root.Q<Label>("player-hp-text-outline");
            _enemyHealthText = _root.Q<Label>("enemy-hp-text");
            _enemyHealthTextOutline = _root.Q<Label>("enemy-hp-text-outline");
            _attackPreviewDigitsElement = _root.Q<VisualElement>("attack-preview-digits");
            _chargeButton = _root.Q<Button>("charge-fire-button");
            _switchMarbleButton = _root.Q<Button>("switch-marble-button");
            _currentMarbleDisplayMotion = _root.Q<VisualElement>("current-marble-display-motion");
            _currentMarbleIcon = _root.Q<VisualElement>("current-marble-icon");
            _launchButtonArtLabel = _root.Q<VisualElement>("launch-button-art-label");
            ApplyDynamicFont(_root);
            if (_collisionDamageFeedbackLayer != null)
                _collisionDamageFeedback = new BattleCollisionDamageFeedback(_collisionDamageFeedbackLayer, _dynamicFont);
            if (_characterHealthFeedbackLayer != null)
                _characterHealthFeedback = new BattleCharacterHealthFeedback(_characterHealthFeedbackLayer, _dynamicFont);
            if (_attackPreviewDigitsElement != null)
            {
                _attackPreviewDigits = new BattleDamageDigitStrip(_attackPreviewDigitsElement);
                _attackPreviewDigits.SetValue(8);
            }
        }

        private void RegisterInput()
        {
            if (_inputBound) return;
            if (_switchMarbleButton != null) _switchMarbleButton.clicked += OnSwitchMarblePressed;
            if (_root != null)
            {
                // Use the root capture phase so the V3 launch action works whether the pointer
                // first hits button art, its label, or another child VisualElement.
                _root.RegisterCallback<PointerDownEvent>(OnRootPointerDown, TrickleDown.TrickleDown);
                _root.RegisterCallback<PointerUpEvent>(OnRootPointerUp, TrickleDown.TrickleDown);
                _root.RegisterCallback<PointerCaptureOutEvent>(OnRootPointerCaptureOut, TrickleDown.TrickleDown);
            }
            _inputBound = true;
        }

        private void UnregisterInput()
        {
            if (!_inputBound) return;
            if (_switchMarbleButton != null) _switchMarbleButton.clicked -= OnSwitchMarblePressed;
            if (_root != null)
            {
                _root.UnregisterCallback<PointerDownEvent>(OnRootPointerDown, TrickleDown.TrickleDown);
                _root.UnregisterCallback<PointerUpEvent>(OnRootPointerUp, TrickleDown.TrickleDown);
                _root.UnregisterCallback<PointerCaptureOutEvent>(OnRootPointerCaptureOut, TrickleDown.TrickleDown);
            }
            _chargePointerId = NoChargePointer;
            _inputBound = false;
        }

        private void ApplyStaticArtwork()
        {
            if (_root == null || _artCatalog == null) return;
            SetBackground("background-top", _artCatalog.BattleBackground);
            SetBackground("background-road", _artCatalog.BattleGround);
            SetBackground("background-bottom", _artCatalog.BottomBackground);
            SetBackground("player-weapon", _artCatalog.PlayerWeapon);
            SetBackground("player-character", _artCatalog.PlayerCharacter);
            SetBackground("enemy-character", _artCatalog.EnemyCharacter);
            SetBackground("player-hud-back", _artCatalog.PlayerInfoBack);
            SetBackground("player-avatar", _artCatalog.PlayerAvatar);
            SetBackground("player-hp-back", _artCatalog.PlayerHealthBack);
            SetBackground("player-hp-fill", _artCatalog.PlayerHealthFill);
            SetBackground("enemy-hud-back", _artCatalog.EnemyInfoBack);
            SetBackground("enemy-avatar", _artCatalog.EnemyAvatar);
            SetBackground("enemy-hp-back", _artCatalog.EnemyHealthBack);
            SetBackground("enemy-hp-fill", _artCatalog.EnemyHealthFill);
            SetBackground("damage-back", _artCatalog.DamageBack);
            SetBackground("damage-title", _artCatalog.DamageTitle);
            SetBackground("attack-countdown-background", _artCatalog.AttackCountdownBackground);
            SetBackground("attack-countdown-track", _artCatalog.AttackCountdownTrack);
            SetBackground("current-step-indicator", _artCatalog.CurrentStepIndicator);
            SetBackground("enemy-attack-icon", _artCatalog.EnemyAttackIcon);
            SetBackground("board-background", _artCatalog.BoardTexture);
            SetBackground("board-frame", _artCatalog.BoardFrame);
            SetBackground("launcher-spring", _artCatalog.LauncherSpring);
            SetBackground("launcher-cap", _artCatalog.LauncherSpringCap);
            SetBackground("launcher-marble", _artCatalog.LauncherLoadedMarble);
            SetBackground("battle-bottom-panel-background", _artCatalog.BattleBottomPanelBackground);
            SetBackground("current-marble-display-background", _artCatalog.CurrentMarbleDisplayBackground);
            SetBackground("charge-fire-button", _artCatalog.LaunchButtonBackground);
            SetBackground("switch-marble-button", _artCatalog.SwitchMarbleButtonBackground);
            SetBackground("switch-marble-button-icon", _artCatalog.SwitchMarbleButtonIcon);
            SetBackground("slot-0", _artCatalog.SlotX3);
            SetBackground("slot-1", _artCatalog.SlotX1);
            SetBackground("slot-2", _artCatalog.SlotX1);
            SetBackground("slot-3", _artCatalog.SlotX2);
            SetBackground("slot-4", _artCatalog.StarSlot);
            SetBackground("slot-5", _artCatalog.SlotX2);
            SetBackground("slot-6", _artCatalog.SlotX1);
            SetBackground("slot-7", _artCatalog.SlotX3);
            _root.Query<VisualElement>(className: "slot-divider").ForEach(divider => divider.style.backgroundImage = new StyleBackground(_artCatalog.SlotDivider));
            _root.Query<VisualElement>(className: "peg").ForEach(peg => peg.style.backgroundImage = new StyleBackground(_artCatalog.NormalPeg));
            _root.Query<VisualElement>(className: "peg-slope-left").ForEach(peg => peg.style.backgroundImage = new StyleBackground(_artCatalog.SlopePegLeft));
            _root.Query<VisualElement>(className: "peg-slope-right").ForEach(peg => peg.style.backgroundImage = new StyleBackground(_artCatalog.SlopePegRight));
            RebuildEnemyAttackCountdownNodes();
        }

        /// <summary>Keeps the authored multiplier art synchronized with the board's live rules.</summary>
        public void SetSettlementSlotMultipliers(System.Collections.Generic.IReadOnlyList<float> multipliers)
        {
            Bind();
            if (_artCatalog == null || multipliers == null) return;

            for (int index = 0; index < multipliers.Count; index++)
            {
                if (index == 4) continue;
                Sprite sprite = GetMultiplierSlotSprite(multipliers[index]);
                if (sprite != null) SetBackground("slot-" + index, sprite);
            }
        }

        private Sprite GetMultiplierSlotSprite(float multiplier)
        {
            if (Mathf.Approximately(multiplier, 1f)) return _artCatalog.SlotX1;
            if (Mathf.Approximately(multiplier, 2f)) return _artCatalog.SlotX2;
            if (Mathf.Approximately(multiplier, 3f)) return _artCatalog.SlotX3;
            return null;
        }

        private void RebuildEnemyAttackCountdownNodes()
        {
            if (_attackCountdownStepLayer == null) return;
            _attackCountdownStepLayer.Clear();
            if (_artCatalog == null || _artCatalog.AttackStepNode == null || _enemyCountdownSteps <= 1) return;

            // The yellow endpoint is a separate PSD layer on the player side. The normal nodes
            // include the monster's right-side starting position and remain at their authored
            // 24px size while their count is generated per monster type.
            for (int index = 1; index <= _enemyCountdownSteps; index++)
            {
                var node = new VisualElement { pickingMode = PickingMode.Ignore };
                node.AddToClassList("attack-countdown-step-node");
                node.style.backgroundImage = new StyleBackground(_artCatalog.AttackStepNode);
                float centerX = 22f + 210f * index / _enemyCountdownSteps;
                node.style.left = centerX - 12f;
                _attackCountdownStepLayer.Add(node);
            }
        }

        private void SetEnemyAttackIconPosition(float normalizedPosition, float scale, float horizontalOffset = 0f)
        {
            if (_enemyAttackIcon == null) return;
            // Countdown progress grows with player attacks, so move the right-side monster icon
            // toward the left-side yellow player endpoint.
            float centerX = Mathf.Lerp(232f, 22f, Mathf.Clamp01(normalizedPosition)) + horizontalOffset;
            _enemyAttackIcon.style.left = centerX - 20.5f;
            _enemyAttackIcon.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        private void ApplyLauncherCompression(float chargeFraction)
        {
            _launcherChargeFraction = Mathf.Clamp(chargeFraction, -0.06f, 1f);
            if (_launcherSpring != null)
            {
                _launcherSpring.style.scale = new Scale(new Vector3(1f, 1f - _launcherChargeFraction, 1f));
            }

            // UI Toolkit uses positive Y downward. Translates preserve the UI Builder-authored
            // left/top values and move the rigid cap/marble down by the collapsed spring length.
            float downwardOffset = LauncherSpringHeight * _launcherChargeFraction;
            var shift = new Translate(
                new Length(0f, LengthUnit.Pixel),
                new Length(downwardOffset, LengthUnit.Pixel),
                0f);
            if (_launcherCap != null) _launcherCap.style.translate = shift;
            if (_launcherMarble != null) _launcherMarble.style.translate = shift;
        }

        private void StopLauncherReleaseAnimation()
        {
            if (_launcherReleaseCoroutine == null) return;
            StopCoroutine(_launcherReleaseCoroutine);
            _launcherReleaseCoroutine = null;
        }

        private void SetBackground(string elementName, Sprite sprite)
        {
            if (sprite == null) return;
            VisualElement element = _root.Q<VisualElement>(elementName);
            if (element != null) element.style.backgroundImage = new StyleBackground(sprite);
        }

        private void ApplyDynamicFont(VisualElement root)
        {
            if (_dynamicFont == null) return;
            root.Query<TextElement>().ForEach(text => text.style.unityFont = _dynamicFont);
        }

        private void OnSwitchMarblePressed()
        {
            if (_switchInProgress || _controlsDisabled || !_canSwitchMarbles) return;
            MarbleSwitchRequested?.Invoke();
        }

        private void OnRootPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || _chargePointerId != NoChargePointer || _switchInProgress || _controlsDisabled || !_canLaunch ||
                _chargeButton == null || !_chargeButton.worldBound.Contains(evt.position)) return;

            _chargePointerId = evt.pointerId;
            _chargeButton.CapturePointer(evt.pointerId);
            SetChargeButtonPressed(true);
            ChargeStarted?.Invoke();
        }

        private void OnRootPointerUp(PointerUpEvent evt)
        {
            ReleaseChargePointer(evt.pointerId);
        }

        private void OnRootPointerCaptureOut(PointerCaptureOutEvent evt)
        {
            ReleaseChargePointer(evt.pointerId);
        }

        private void ReleaseChargePointer(int pointerId)
        {
            if (_chargePointerId != pointerId) return;
            if (_chargeButton != null && _chargeButton.HasPointerCapture(pointerId)) _chargeButton.ReleasePointer(pointerId);
            _chargePointerId = NoChargePointer;
            SetChargeButtonPressed(false);
            ChargeReleased?.Invoke();
        }

        private void ResetButtonPressVisuals()
        {
            SetChargeButtonPressed(false);
        }

        private void RefreshBottomControlAvailability()
        {
            if (_chargeButton != null) _chargeButton.SetEnabled(!_controlsDisabled && _canLaunch && !_switchInProgress);
            if (_switchMarbleButton != null)
            {
                _switchMarbleButton.style.display = _canSwitchMarbles ? DisplayStyle.Flex : DisplayStyle.None;
                _switchMarbleButton.SetEnabled(!_controlsDisabled && _canSwitchMarbles && !_switchInProgress);
            }
        }

        private void SetCurrentMarbleIcon(string marbleId)
        {
            if (_currentMarbleIcon == null || _artCatalog == null) return;
            Sprite icon = _artCatalog.GetMarbleIcon(marbleId);
            if (icon != null) _currentMarbleIcon.style.backgroundImage = new StyleBackground(icon);
        }

        private System.Collections.IEnumerator AnimateMarbleSwitch(MarbleDefinition nextMarble, Action applySelection)
        {
            const float halfDuration = MarbleSwitchSeconds * 0.5f;
            float elapsed = 0f;
            while (elapsed < halfDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                SetCurrentMarbleDisplayOffset(Mathf.SmoothStep(0f, MarbleSwitchTravelPixels, Mathf.Clamp01(elapsed / halfDuration)));
                yield return null;
            }

            SetCurrentMarbleDisplayOffset(MarbleSwitchTravelPixels);
            applySelection?.Invoke();
            SetCurrentMarbleIcon(nextMarble.Id);

            elapsed = 0f;
            while (elapsed < halfDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                SetCurrentMarbleDisplayOffset(Mathf.SmoothStep(MarbleSwitchTravelPixels, 0f, Mathf.Clamp01(elapsed / halfDuration)));
                yield return null;
            }

            SetCurrentMarbleDisplayOffset(0f);
            _switchInProgress = false;
            _marbleSwitchCoroutine = null;
            RefreshBottomControlAvailability();
        }

        private void SetCurrentMarbleDisplayOffset(float x)
        {
            if (_currentMarbleDisplayMotion == null) return;
            _currentMarbleDisplayMotion.style.translate = new Translate(new Length(x, LengthUnit.Pixel), new Length(0f, LengthUnit.Pixel), 0f);
        }

        private void StopMarbleSwitchAnimation()
        {
            if (_marbleSwitchCoroutine != null) StopCoroutine(_marbleSwitchCoroutine);
            _marbleSwitchCoroutine = null;
            _switchInProgress = false;
            SetCurrentMarbleDisplayOffset(0f);
        }

        private static void SetButtonPressedVisual(VisualElement button, Sprite normalSprite, Sprite pressedSprite, bool pressed,
            VisualElement firstContent, VisualElement secondContent)
        {
            if (button != null)
            {
                Sprite background = pressed && pressedSprite != null ? pressedSprite : normalSprite;
                if (background != null) button.style.backgroundImage = new StyleBackground(background);
            }

            Translate contentOffset = new Translate(new Length(0f, LengthUnit.Pixel), new Length(pressed ? ButtonPressOffsetY : 0f, LengthUnit.Pixel), 0f);
            if (firstContent != null) firstContent.style.translate = contentOffset;
            if (secondContent != null) secondContent.style.translate = contentOffset;
        }

        private static void AnimateHealthFill(VisualElement fill, HealthFillAnimation animation, int current, int maximum)
        {
            var ratio = maximum > 0 ? Mathf.Clamp01((float)current / maximum) : 0f;
            AnimateHealthFillRatio(fill, animation, ratio);
        }

        private static void AnimateHealthFillRatio(VisualElement fill, HealthFillAnimation animation, float ratio)
        {
            if (fill == null) return;
            ratio = Mathf.Clamp01(ratio);
            float targetWidth = HealthFillFullWidth * ratio;
            if (!animation.IsInitialized)
            {
                animation.IsInitialized = true;
                SetHealthFillWidth(fill, animation, targetWidth);
                return;
            }

            float startWidth = float.IsNaN(animation.DisplayedWidth)
                ? ReadDisplayedWidth(fill, targetWidth)
                : animation.DisplayedWidth;

            animation.ScheduledItem?.Pause();
            animation.ScheduledItem = null;

            if (Mathf.Approximately(startWidth, targetWidth))
            {
                SetHealthFillWidth(fill, animation, targetWidth);
                return;
            }

            float startedAt = Time.unscaledTime;
            animation.ScheduledItem = fill.schedule.Execute(() =>
            {
                float progress = Mathf.Clamp01((Time.unscaledTime - startedAt) / HealthFillAnimationSeconds);
                // Cubic ease-out: fast response on impact, then a gentle settle into the target.
                float easedProgress = 1f - Mathf.Pow(1f - progress, 3f);
                SetHealthFillWidth(fill, animation, Mathf.Lerp(startWidth, targetWidth, easedProgress));

                if (progress < 1f) return;
                animation.ScheduledItem?.Pause();
                animation.ScheduledItem = null;
            }).Every(16);
        }

        private static float ReadDisplayedWidth(VisualElement fill, float fallback)
        {
            float width = fill.resolvedStyle.width;
            return float.IsNaN(width) ? fallback : Mathf.Max(0f, width);
        }

        private static void SetHealthFillWidth(VisualElement fill, HealthFillAnimation animation, float width)
        {
            animation.DisplayedWidth = Mathf.Clamp(width, 0f, HealthFillFullWidth);
            fill.style.width = animation.DisplayedWidth;
        }

        private static void StopHealthFillAnimation(HealthFillAnimation animation)
        {
            animation.ScheduledItem?.Pause();
            animation.ScheduledItem = null;
            animation.DisplayedWidth = float.NaN;
            animation.IsInitialized = false;
        }

        private sealed class VolleyEnemyVisual
        {
            public VolleyEnemyVisual(VisualElement root, Label health, VisualElement flash)
            {
                Root = root;
                Health = health;
                Flash = flash;
            }

            public VisualElement Root { get; }
            public Label Health { get; }
            public VisualElement Flash { get; }
            public float LastFlashTime { get; set; }
            public IVisualElementScheduledItem FlashAnimation { get; set; }
        }

        private sealed class HealthFillAnimation
        {
            public IVisualElementScheduledItem ScheduledItem;
            public float DisplayedWidth = float.NaN;
            public bool IsInitialized;
        }
    }
}
