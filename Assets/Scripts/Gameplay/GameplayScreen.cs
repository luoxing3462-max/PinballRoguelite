using System;
using System.Collections;
using UnityEngine;

namespace PinballRoguelite
{
    public sealed class GameplayScreen : MonoBehaviour
    {
        public enum CombatTurn
        {
            PlayerInput,
            PlayerLaunch,
            EnemyMove,
            EnemyAttack,
            Result
        }

        private enum TriggerRewardContext
        {
            None,
            StarSlot,
            Victory
        }

        private sealed class DefenseVolleyRequest
        {
            public int RemainingProjectiles;
            public bool IsSupplementary;

            public DefenseVolleyRequest(int projectileCount, bool isSupplementary)
            {
                RemainingProjectiles = projectileCount;
                IsSupplementary = isSupplementary;
            }
        }

        public event Action LevelWon;
        public event Action VictoryTriggerRewardCompleted;
        public event Action RetryRequested;
        public event Action RestartRunRequested;
        private bool v4StartedBattle;
        private int v4LocalLevel;
        private int runLevelCount;

        public LevelConfig Config { get; private set; }
        public PinballBoard Board { get; private set; }
        public CombatDisplay Combat { get; private set; }
        public ScoreManager Score { get; } = new ScoreManager();
        public ScoreManager EnemyScore { get; } = new ScoreManager();
        public int ShotsUsed { get; private set; }
        public int ActiveMarbleCount { get; private set; }
        public CombatTurn CurrentTurn { get; private set; }
        /// <summary>
        /// The player can keep firing until the enemy countdown reaches its attack step.
        /// <see cref="ShotsUsed"/> remains a per-countdown-cycle stat for combat feedback,
        /// but it must never be used as a hard input cap.
        /// </summary>
        public bool CanLaunchPlayerMarble => CurrentTurn == CombatTurn.PlayerInput && !launchInProgress && !resultShown && !starRewardOpen
            && (!useV4FullscreenGameplay || v4Board == null || (!v4ModalPaused && v4BattleUi?.RapidHeld != true && v4Board.IsBoardResolved && v4Board.CanSupplyLaunch && v4Board.LauncherHasMarble && !v4ReloadPending && !v4OutcomeQueued && !v4CardRewardOpen && !HasOfferableV4CardReward));

        private const float FailedLaunchTimeout = 3.8f;
        private const float TriggerRewardUiReadyTimeout = 1f;
        // Marble already settles itself after 14 seconds. This wider guard only recovers a
        // missing settlement callback so the battle controls cannot remain locked forever.
        private const float PlayfieldSettlementTimeout = 15.5f;
        [SerializeField] private LaunchPhysicsSettings launchPhysics = new LaunchPhysicsSettings();
        [SerializeField] private MarbleRecoverySettings marbleRecovery = new MarbleRecoverySettings();
        [Header("Defense Volley Prototype")]
        [SerializeField] private bool useDefenseVolleyPrototype = true;
        [SerializeField] private DefenseVolleySettings defenseVolley = new DefenseVolleySettings();
        [Header("V4 Fullscreen Pinball")]
        [Tooltip("The V4 board is the formal gameplay path. The legacy board and defense-volley code remain available for rollback.")]
        [SerializeField] private bool useV4FullscreenGameplay = true;
        [SerializeField] private V4PinballSettings v4Settings = new V4PinballSettings();
        [SerializeField] private RandomMultiplierSlotSettings randomMultiplierSlot = new RandomMultiplierSlotSettings();
        private BattleLevel level;
        private string selectedKind = "normal";
        private bool isCharging;
        private float chargeValue;
        private bool launchInProgress;
        private bool enteredPlayfield;
        private float launchWatchTime;
        private bool launchCompletionQueued;
        private bool splitSpawnPending;
        private bool resultShown;
        private bool resultPrimaryHandled;
        private Action resultPrimaryAction;
        private System.Random enemyRandom;
        private RunEffects effects;
        private RunTriggerState triggerState;
        private LaunchBehaviorStats behaviorStats;
        private TriggerManager triggerManager;
        private bool starRewardClaimed;
        private bool starRewardPending;
        private bool starRewardOpen;
        private bool triggerRewardIsUpgrade;
        private TriggerRewardContext triggerRewardContext;
        private Action victoryTriggerRewardCompleted;
        private readonly System.Collections.Generic.Queue<TriggerRewardContext> pendingTriggerRewards = new System.Collections.Generic.Queue<TriggerRewardContext>();
        private int totalPlayerLaunches;
        private bool launchSplitPending;
        private bool battleControlPressVisualActive;
        private MarbleDefinition firstMarble;
        private MarbleDefinition secondMarble;
        private bool canSwitchMarbles;

        private GameplayUiView uiView;
        private BattleUIV2Controller battleUiV2;
        private StarTriggerRewardUIController starTriggerRewardUi;
        private CoreSelectionUIController starCoreSelectionUi;
        private RenderTexture playfieldRenderTexture;
        private Camera playfieldCaptureCamera;
        private DefenseVolleyState defenseVolleyState;
        private int activeDefenseVolleyProjectiles;
        private int resolvedDefenseVolleyProjectiles;
        private int queuedDefenseVolleyProjectiles;
        private int defenseVolleyLaunchSequence;
        private int defenseVolleyQueueGeneration;
        private float defenseVolleyLastProgressTime;
        private Coroutine defenseVolleyQueueRoutine;
        private readonly System.Collections.Generic.Queue<DefenseVolleyRequest> defenseVolleyRequests = new System.Collections.Generic.Queue<DefenseVolleyRequest>();
        private V4PinballBoard v4Board;
        private V4BattleUIController v4BattleUi;
        private bool v4OutcomeQueued;
        private bool v4CardRewardOpen;
        private bool v4CardPoolExhausted;
        private bool v4ChargeCheckpointDirty;
        private bool v4ModalPaused;
        private bool v4PauseOpen;
        private readonly System.Collections.Generic.List<UnityEngine.VFX.VisualEffect> pausedEffects = new();
        private float v4TimeScaleBeforeModal;
        private RunState v4Run;
        private V4CardCollection v4Collection;
        private V4ShopCard[] v4CardOffers;
        private readonly System.Random v4CardRandom = new System.Random();
        private OpeningFourChoiceController v4OpeningChoice;
        [SerializeField, Range(0f, 1f)] private float v4OpeningMaskOpacity = .95f;
        private bool v4ReloadPending;
        private float v4ReloadElapsed;
        private const float V4ReloadDuration = .24f;
        private readonly System.Random rapidPower = new System.Random();
        private float rapidNextShot;

        public void Setup(BattleLevel node, GameplayUiView battleUiPrefab, BattleUIV2Controller battleUiV2Prefab, StarTriggerRewardUIController starTriggerRewardUiPrefab,
            CoreSelectionUIController coreSelectionUiPrefab,
            RunEffects runEffects, RunTriggerState runTriggerState, LaunchBehaviorStats runBehaviorStats, int levelCount, System.Collections.Generic.IReadOnlyList<string> equippedMarbleIds, RunState run = null, V4CardCollection collection = null)
        {
            if (battleUiPrefab == null) throw new MissingReferenceException("BattleUI prefab is required.");
            if (battleUiV2Prefab == null) throw new MissingReferenceException("BattleUI_V2 prefab is required.");
            if (starTriggerRewardUiPrefab == null) throw new MissingReferenceException("StarTriggerRewardUI prefab is required.");
            if (coreSelectionUiPrefab == null) throw new MissingReferenceException("CoreSelectionUI prefab is required for star rewards.");
            uiView = Instantiate(battleUiPrefab, transform);
            uiView.name = "BattleUI";
            uiView.Initialize();
            uiView.SetLegacyPresentationVisible(false);
            uiView.SetLegacyInputBridgeEnabled(false);
            battleUiV2 = Instantiate(battleUiV2Prefab, transform);
            battleUiV2.name = "BattleUI_V2";
            battleUiV2.SetPhysicsPreview(false);
            battleUiV2.SetUiToolkitInputEnabled(true);
            firstMarble = MarbleCatalog.Get(equippedMarbleIds != null && equippedMarbleIds.Count > 0 ? equippedMarbleIds[0] : MarbleCatalog.Normal);
            canSwitchMarbles = equippedMarbleIds != null && equippedMarbleIds.Count > 1 &&
                               !string.Equals(equippedMarbleIds[0], equippedMarbleIds[1], System.StringComparison.Ordinal);
            secondMarble = MarbleCatalog.Get(canSwitchMarbles ? equippedMarbleIds[1] : firstMarble.Id);
            uiView.ConfigureMarbleButtons(firstMarble, secondMarble);
            uiView.BindInput(() => SelectMarble(firstMarble.Id), () => SelectMarble(secondMarble.Id), StartCharging, ReleaseLaunch);
            battleUiV2.ConfigureMarbleControls(firstMarble, secondMarble, canSwitchMarbles);
            battleUiV2.MarbleSwitchRequested += SwitchMarble;
            battleUiV2.ChargeStarted += StartCharging;
            battleUiV2.ChargeReleased += ReleaseLaunch;
            Combat = uiView.CombatDisplay;
            level = node;
            runLevelCount = levelCount;
            effects = runEffects ?? new RunEffects();
            triggerState = runTriggerState ?? new RunTriggerState();
            behaviorStats = runBehaviorStats ?? new LaunchBehaviorStats();
            Config = CombatBalanceConfig.CreateLevel(node.Type, node.Layer, levelCount);
            Config.ShotLimit += effects.ShotBonus;
            Score.Reset();
            EnemyScore.Reset();
            ShotsUsed = 0;
            totalPlayerLaunches = 0;
            ActiveMarbleCount = 0;
            selectedKind = firstMarble.Id;
            isCharging = false;
            chargeValue = 0f;
            launchInProgress = false;
            enteredPlayfield = false;
            launchCompletionQueued = false;
            splitSpawnPending = false;
            resultShown = false;
            launchSplitPending = false;
            battleControlPressVisualActive = false;
            starRewardPending = false;
            starRewardOpen = false;
            triggerRewardIsUpgrade = false;
            triggerRewardContext = TriggerRewardContext.None;
            victoryTriggerRewardCompleted = null;
            pendingTriggerRewards.Clear();
            CurrentTurn = CombatTurn.PlayerInput;
            enemyRandom = new System.Random(System.Guid.NewGuid().GetHashCode());
            if (useV4FullscreenGameplay)
            {
                v4Run = run;
                v4Collection = collection;
                SetupV4Gameplay();
                return;
            }
            Board = new PinballBoard(visualArt: uiView.ArtCatalog, randomSlotSettings: randomMultiplierSlot);
            Board.Build(Config, effects, physicsParent: uiView.PlayfieldPhysicsRoot);
            battleUiV2.SetSettlementSlotMultipliers(Board.SettlementSlotMultipliers);
            // BattleUI_V2 is the sole renderer for the animated spring/cap/loaded marble.
            // Keep the board's launcher rails and colliders, but hide its static duplicate art.
            Board.SetLauncherArtworkVisible(false);
            triggerManager = new TriggerManager(Board, triggerState, System.Guid.NewGuid().GetHashCode());
            triggerManager.RestoreInstalledTriggers();
            if (triggerState.TryConsumePendingCore(out TriggerId openingCore) && triggerManager.TryInstallSmart(openingCore, behaviorStats, equippedMarbleIds, out Bumper2D coreBumper))
                uiView.ShowSettlementFeedback($"已安装 {TriggerCatalog.Get(openingCore).DisplayName}：{coreBumper.SlotId}");
            starTriggerRewardUi = Instantiate(starTriggerRewardUiPrefab, transform);
            starTriggerRewardUi.name = "StarTriggerRewardUI";
            starTriggerRewardUi.Hide();
            starCoreSelectionUi = Instantiate(coreSelectionUiPrefab, transform);
            starCoreSelectionUi.name = "StarCoreSelectionUI";
            starCoreSelectionUi.Hide();
            ConfigurePlayfieldCamera();
            Board.StarZone.StarEntered += OnStarEntered;
            SetLauncherLoaded(true, selectedKind);
            Combat.Configure(level.Type, Config.Title, Config.TargetScore, Config.Accent, Config.ShotLimit);
            Combat.ConfigurePlayerHealth(effects.MaximumHealth);
            Combat.SetPlayerHealth(effects.CurrentHealth);
            ConfigureDefenseVolleyPrototype();
            activeDefenseVolleyProjectiles = 0;
            resolvedDefenseVolleyProjectiles = 0;
            queuedDefenseVolleyProjectiles = 0;
            defenseVolleyLaunchSequence = 0;
            defenseVolleyQueueGeneration = 0;
            defenseVolleyLastProgressTime = Time.unscaledTime;
            defenseVolleyQueueRoutine = null;
            defenseVolleyRequests.Clear();
            battleUiV2.ConfigureEnemyAttackCountdown(Combat.EnemyCountdownSteps);
            uiView.SetBoardHint("选择弹珠，按住蓄力：右下上行 → 顶部弧轨左转 → 进入中央");
            UpdateHud();
            UpdateButtons();
        }

        private void SetupV4Gameplay()
        {
            useDefenseVolleyPrototype = false;
            v4OutcomeQueued = false;
            v4BattleUi = V4BattleUIController.Create(battleUiV2, transform);
            v4BattleUi.ChargeStarted += StartCharging;
            v4BattleUi.ChargeReleased += ReleaseLaunch;
            v4BattleUi.PauseRequested += OpenPauseMenu;
            v4BattleUi.ResumeRequested += ContinueFromPause;
            v4BattleUi.RestartLevelRequested += () => LeavePausedLevel(true);
            v4BattleUi.ExitLevelRequested += () => LeavePausedLevel(false);
            v4BattleUi.CardRequested += RequestV4CardReward;
            v4BattleUi.CardSelected += ChooseV4Card;
            try
            {
                BuildV4Board(level.Continuous ? level : null);
            }
            catch (InvalidBoardLayoutException error) when (level.Continuous)
            {
                Debug.LogWarning($"{error.Message} Loading verified V1 fallback.");
                v4Board.Root.gameObject.SetActive(false);
                v4Board.Dispose();
                BuildV4Board(ContinuousLevels.SafeBoard(level));
            }
            v4Board.CardChargeChanged += (_, __) => v4ChargeCheckpointDirty = true;
            // A serialized V4 settings object from an earlier prototype can contain zero even
            // though the current inspector range starts at one.  Never enter a playable V4
            // board with an empty *new* inventory: that would disable the only launch control
            // before the player can take a turn.
            int startingAmmo = Mathf.Max(1, v4Settings != null ? v4Settings.startingAmmo : V4PinballSettings.DefaultStartingAmmo);
            if (!effects.HasV4AmmoInventory)
                effects.SetV4Ammo(startingAmmo);
            v4Board.AmmoChanged += ammo => { effects.SetV4Ammo(ammo); UpdateV4Input(); };
            v4Board.SetInventory(effects.V4Ammo, effects.Coins);
            v4ReloadPending = v4Board.CanSupplyLaunch && v4Board.IsRecycleVortexTransitioning;
            v4ReloadElapsed = V4ReloadDuration;
            ConfigurePlayfieldCamera();
            v4BattleUi.SetGold(v4Board.Gold);
            v4BattleUi.SetCardCharge(v4Board.CardCharge, v4Board.CardChargeRequired, v4Settings.inactiveCardOpacity);
            uiView.SetBoardHint(GameText.Tr("V4：有限弹药已装填。短按低力度，长按蓄力；碰撞怪物直接造成伤害。"));
            if (v4Run != null)
            {
                if (level.Continuous)
                {
                    v4StartedBattle = v4Collection.RunCheckpoint?.startedBattle == true;
                    if (v4Run.AwaitingConfirmation)
                    {
                        resultShown = true;
                        CurrentTurn = CombatTurn.Result;
                        ContinueV4SettledVictory();
                    }
                    else TryOpenV4CardReward();
                }
                else if (v4Board.CoreRestoreFailed || !v4Run.V4OpeningCore.HasValue)
                {
                    ShowV4CoreChoice();
                    if (v4Board.CoreRestoreFailed)
                        v4OpeningChoice.ShowError("已有核心柱的槽位无法恢复，请检查槽位配置。", AbandonV4CoreChoice);
                }
                else if (v4Run.PreparationPending)
                    ShowV4Preparation();
                else if (v4Run.V4CoreRewardPending || v4Run.V4BossResultPending)
                {
                    resultShown = true;
                    CurrentTurn = CombatTurn.Result;
                    ContinueV4SettledVictory();
                }
                else if (v4Board.HasPendingCardReward)
                    TryOpenV4CardReward();
            }
            UpdateV4Input();
        }

        private void BuildV4Board(BattleLevel generated)
        {
            bool bossLevel = (generated ?? level).Type == BattleLevelType.Boss;
            v4Board = new V4PinballBoard(v4Settings, uiView.ArtCatalog, v4Run?.BattleSeed ?? System.Guid.NewGuid().GetHashCode(), generated);
            v4Board.AttachRunCards(v4Run?.V4Cards);
            v4Board.ApplyPermanentTalents(v4Collection);
            v4Board.GoldRewards = v4Run?.Progression.goldRewards;
            v4Board.EliteEncounter = level?.Type == BattleLevelType.Elite;
            v4Board.ChapterEncounter = generated?.Encounter ?? level?.Encounter;
            v4Board.RestartWithInitialPegs = level.Continuous && v4Collection?.RunCheckpoint?.startedBattle == false;
            v4Board.IsGoldClaimed = source => v4Run?.HasBattleGoldClaim(source, v4Collection) == true;
            v4Board.TryCreditGold = (source, amount, lucky, kind) => v4Run != null
                ? v4Run.TryRecordBattleGold(level, v4Collection, source, amount, lucky, kind)
                : v4Collection?.Credit(amount + lucky) != false;
            v4Board.GoldChanged += gold =>
            {
                if (gold > effects.Coins) effects.AddCoins(gold - effects.Coins);
                v4BattleUi?.SetGold(gold);
            };
            v4Board.CardChargeChanged += (current, required) => v4BattleUi?.SetCardCharge(current, required, v4Settings.inactiveCardOpacity);
            v4Board.MarbleRetired += _ => EvaluateV4Outcome();
            v4Board.AllRequiredMonstersDefeated += EvaluateV4Outcome;
            v4Board.MonsterDamaged += (monster, damage) =>
            {
                if (playfieldCaptureCamera == null) return;
                Vector3 viewport = playfieldCaptureCamera.WorldToViewportPoint(monster.transform.position);
                v4BattleUi.ShowMonsterDamage(damage, viewport);
            };
            v4LocalLevel = level.Number;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            v4CardsClaimedOnEntry = v4Run?.V4Cards.RewardsClaimed ?? 0;
            if (bossLevel) Debug.Log($"[V4CardBattle] enteringBoss cardsEarned={v4CardsClaimedOnEntry}", this);
#endif
            v4Board.Build(uiView.PlayfieldPhysicsRoot, bossLevel, v4LocalLevel, v4Run?.Progression?.territoryDifficulty ?? 1,
                level.Continuous ? null : v4Run?.V4CoreInstallations);
        }

        private void ConfigureDefenseVolleyPrototype()
        {
            if (!useDefenseVolleyPrototype) return;
            defenseVolleyState = new DefenseVolleyState();
            defenseVolleyState.Configure(defenseVolley.CreateEnemyHealthValues());
            Combat.SetEnemyHealth(defenseVolleyState.TotalCurrentHealth, defenseVolleyState.TotalMaximumHealth);
            battleUiV2?.ConfigureDefenseVolley(defenseVolleyState);
        }

        private void Update()
        {
            if (useV4FullscreenGameplay)
            {
                UpdateV4Gameplay();
                return;
            }
            RestoreReleasedBattleControlVisuals();

            // Normal and elite victory rewards intentionally keep resultShown true while the
            // trigger-reward overlay is open. Process that overlay first so its click fallback
            // is not swallowed by the hidden legacy result-panel path.
            if (starRewardOpen)
            {
                HandleTriggerRewardPointerFallback();
                return;
            }

            if (resultShown)
            {
                HandleResultPointerFallback();
                return;
            }

            HandleBattleControlPointerFallback();

            if (isCharging)
            {
                chargeValue = Mathf.Min(launchPhysics.MaximumChargeTime, chargeValue + Time.deltaTime);
                var chargePercent = launchPhysics.GetChargePercent(chargeValue);
                uiView.SetCharge(chargePercent, true);
                battleUiV2?.SetLauncherCharge(chargePercent);
                uiView.SetLaunchLabel($"蓄力 {Mathf.RoundToInt(chargePercent)}%\n松开发射");
                uiView.SetBoardHint($"蓄力 {Mathf.RoundToInt(chargePercent)} / 100，松开发射");
            }

            if (!launchInProgress || resultShown || Board == null) return;
            // This watchdog unlocks a launch that has lost its physics callback. It must keep
            // advancing even if a UI overlay or external pause changes the scaled game clock.
            launchWatchTime += Time.unscaledDeltaTime;

            // A marble can be removed by Unity (for example after a collider/scene rebuild)
            // before it reaches the explicit launcher-exit probe below.  Previously that left
            // the turn in PlayerLaunch with no object capable of sending a Settled callback.
            // Check the board registry first so this recovery does not depend on the visual
            // marble still being on screen.
            int activeBoardMarbleCount = GetActiveBoardMarbleCount();
            if (!splitSpawnPending && activeBoardMarbleCount == 0)
            {
                if (enteredPlayfield)
                    RecoverOrphanedLaunch();
                else
                {
                    Debug.LogWarning("Launch lost its marble before entering the playfield; cancelling without advancing combat.", this);
                    ResetFailedLaunch();
                }
                return;
            }

            if (enteredPlayfield)
            {
                if (!splitSpawnPending)
                {
                    if (ActiveMarbleCount != activeBoardMarbleCount)
                        ActiveMarbleCount = activeBoardMarbleCount;
                }

                if (launchWatchTime >= PlayfieldSettlementTimeout)
                    SettleStalledPlayfieldMarbles();
                return;
            }

            var returnedToLauncher = false;
            foreach (var marble in Board.ActiveMarbles)
            {
                if (marble == null || !marble.IsActive) continue;
                var position = marble.transform.position;
                if (position.x < PinballBoard.LaunchExitX && position.y > PinballBoard.LaunchExitY)
                {
                    enteredPlayfield = true;
                    if (marble.RequestSplit())
                        uiView.SetBoardHint("出仓分裂！母弹珠已变为 2 颗子弹珠，全部结束后统一结算");
                    else uiView.SetBoardHint("出仓成功，弹珠已沿顶部弧轨进入中央碰撞区");
                    return;
                }
                if (launchWatchTime > 0.5f && position.y < -3.55f && marble.Body.linearVelocity.y < 0f)
                    returnedToLauncher = true;
            }
            if (returnedToLauncher || launchWatchTime >= FailedLaunchTimeout)
                ResetFailedLaunch();
        }

        /// <summary>
        /// BattleUI_V2 is a visual UI Toolkit layer while this project still uses UGUI's legacy
        /// StandaloneInputModule for gameplay controls. Route the pointer through the original
        /// button rectangles as a fallback so an overlay cannot make the visible controls inert.
        /// Button callbacks can invoke the same methods in the same frame; these methods are
        /// intentionally idempotent behind the current-turn and charging guards.
        /// </summary>
        private void HandleBattleControlPointerFallback()
        {
            if (uiView == null || CurrentTurn != CombatTurn.PlayerInput || resultShown || starRewardOpen) return;

            Vector2 pointerPosition = Input.mousePosition;
            if (Input.GetMouseButtonDown(0))
            {
                bool overVisibleLaunchButton = battleUiV2 != null && battleUiV2.IsPointerOverChargeButton(pointerPosition);
                bool overLegacyLaunchButton = uiView.UsesLegacyInputBridge && uiView.IsPointerOverLaunchButton(pointerPosition);
                if (overVisibleLaunchButton || overLegacyLaunchButton)
                {
                    battleUiV2?.SetChargeButtonPressed(true);
                    battleControlPressVisualActive = true;
                    StartCharging();
                }
            }

            if (!Input.GetMouseButtonUp(0)) return;
            RestoreReleasedBattleControlVisuals();
            if (isCharging) ReleaseLaunch();
        }

        private void RestoreReleasedBattleControlVisuals()
        {
            if (!battleControlPressVisualActive || Input.GetMouseButton(0)) return;
            battleUiV2?.SetChargeButtonPressed(false);
            battleControlPressVisualActive = false;
        }

        private void HandleTriggerRewardPointerFallback()
        {
            if (!Input.GetMouseButtonDown(0)) return;
            if (starCoreSelectionUi != null && starCoreSelectionUi.TryProcessScreenPosition(Input.mousePosition)) return;
            starTriggerRewardUi?.TryChooseAtScreenPosition(Input.mousePosition);
        }

        private void LateUpdate()
        {
            // PinballBoardArea is user-editable in the BattleUI prefab. Read, never write,
            // its RectTransform so physics follows editor layout changes without resetting UI.
            if (Board == null && v4Board == null) return;
            ConfigurePlayfieldCamera();
        }

        private void UpdateV4Gameplay()
        {
            if (v4Board == null) return;
            if (v4PauseOpen) return;
            FlushV4CardCheckpoint();
            if (v4ModalPaused)
            {
                if (Input.GetMouseButtonUp(0))
                {
                    if (v4OpeningChoice != null) v4OpeningChoice.TryClickAtScreenPosition(Input.mousePosition);
                    else if (v4CardRewardOpen) v4BattleUi.TrySelectRewardAtScreenPosition(Input.mousePosition);
                }
                return;
            }
            if (resultShown || v4OutcomeQueued) return;
            v4Board.ResolveChapterShot();
            // Wait until the physics step has delivered all contacts before choosing reward priority.
            if (v4Board.AllMonstersDefeated && v4Board.IsBoardResolved)
            {
                EvaluateV4Outcome();
                return;
            }
            if (TryOpenV4CardReward()) return;
            if (!v4Board.CanSupplyLaunch && v4Board.IsBoardResolved) EvaluateV4Outcome();
            if (v4OutcomeQueued) return;
            if (v4ReloadPending)
            {
                if (v4ReloadElapsed < V4ReloadDuration)
                {
                    v4ReloadElapsed += Time.deltaTime;
                    v4Board.SetReloadProgress(v4ReloadElapsed / V4ReloadDuration);
                }
                if (v4ReloadElapsed >= V4ReloadDuration && !v4Board.IsRecycleVortexTransitioning)
                {
                    v4ReloadPending = false;
                    UpdateV4Input();
                }
            }
            if (v4BattleUi.RapidHeld) UpdateRapidFire();
            HandleV4LaunchPointerFallback();
            if (isCharging)
            {
                chargeValue = Mathf.Min(launchPhysics.MaximumChargeTime, chargeValue + Time.deltaTime);
                float travel = v4BattleUi.SetLaunchCharge(true, launchPhysics.GetChargePercent(chargeValue));
                v4Board.SetLauncherTravel(travel);
            }
            EvaluateV4Outcome();
        }

        /// <summary>
        /// V4 owns a separate UIDocument. Some Editor/input-module combinations render that
        /// document but do not forward PointerDown/PointerUp. Hit-test the actual Toolkit button
        /// and reuse the same charging methods as the normal UI callbacks.
        /// </summary>
        private void HandleV4LaunchPointerFallback()
        {
            if (v4BattleUi == null || CurrentTurn != CombatTurn.PlayerInput || resultShown || v4CardRewardOpen)
                return;

            if (Input.GetMouseButtonDown(0) && v4BattleUi.IsPointerOverLaunchButton(Input.mousePosition))
            {
                Debug.Log("[V4Launch] Fallback PointerDown hit the launch button.", this);
                StartCharging();
            }

            if (Input.GetMouseButtonUp(0) && isCharging)
            {
                Debug.Log("[V4Launch] Fallback PointerUp releases the launch.", this);
                ReleaseLaunch();
            }
        }

        private bool CanHoldRapidFire => level?.Continuous == true && !isCharging && !v4ModalPaused &&
            !resultShown && !v4OutcomeQueued && !v4CardRewardOpen && v4Board.CanSupplyLaunch &&
            !v4Board.AllMonstersDefeated && !(v4Board.IsBoardResolved && HasOfferableV4CardReward);

        private void UpdateRapidFire()
        {
            if (!CanHoldRapidFire)
            {
                v4BattleUi.SetRapidEnabled(false);
                return;
            }
            if (v4ReloadPending || Time.time - v4BattleUi.RapidPressedAt < Mathf.Max(.05f, v4Settings.rapidHoldSeconds) ||
                !v4Board.CanRapidLaunch) return;

            // While a shot is still in play, reload only after its marble has passed the gate.
            if (!v4Board.LauncherHasMarble)
            {
                v4ReloadPending = true;
                v4ReloadElapsed = 0f;
                v4Board.SetLauncherTravel(0f);
                v4Board.SetReloadProgress(0f);
                UpdateV4Input();
                return;
            }
            if (Time.time >= rapidNextShot)
                LaunchV4((float)rapidPower.NextDouble(), true);
        }

        private void UpdateV4Input()
        {
            if (v4BattleUi == null || v4Board == null) return;
            // Do not disable the Toolkit button while it owns a pointer press.  Disabling it
            // during charging can swallow PointerUp and leave the launch permanently locked.
            // StartCharging/ReleaseLaunch still validate the turn state, so this does not allow
            // a duplicate launch.
            bool locked = CurrentTurn != CombatTurn.PlayerInput || launchInProgress || resultShown || v4OutcomeQueued ||
                !v4Board.IsBoardResolved || HasOfferableV4CardReward;
            if (!v4ReloadPending && !locked)
            {
                if (!isCharging) v4Board.SetLauncherTravel(0f);
                v4Board.SetLauncherLoaded(v4Board.CanSupplyLaunch);
                if (!isCharging && v4Board.CanSupplyLaunch) v4Board.SetReloadProgress(1f);
            }
            v4BattleUi.SetRapidEnabled(CanHoldRapidFire);
            v4BattleUi.SetPauseAvailable(CanPauseLevel);
            v4BattleUi.SetAmmo(v4Board.Ammo, v4Board.LauncherHasMarble);
            v4BattleUi.SetInputLocked(locked || v4ReloadPending || v4ModalPaused, v4Board.CanSupplyLaunch ? 1 : 0);
        }

        private void SelectMarble(string kind)
        {
            if (CurrentTurn != CombatTurn.PlayerInput || launchInProgress || isCharging || resultShown || starRewardOpen) return;
            selectedKind = kind;
            SetLauncherLoaded(true, selectedKind);
            uiView.SetBoardHint("已装填" + MarbleCatalog.Get(kind).DisplayName + "：" + MarbleCatalog.Get(kind).Description);
            UpdateButtons();
        }

        private void SwitchMarble()
        {
            if (!canSwitchMarbles || isCharging || CurrentTurn != CombatTurn.PlayerInput || launchInProgress || resultShown || starRewardOpen)
                return;

            MarbleDefinition next = selectedKind == firstMarble.Id ? secondMarble : firstMarble;
            battleUiV2?.BeginMarbleSwitch(next, () => SelectMarble(next.Id));
        }

        private void StartCharging()
        {
            if (!CanLaunchPlayerMarble || isCharging)
            {
                if (useV4FullscreenGameplay)
                    Debug.LogWarning($"[V4Launch] Charge rejected: turn={CurrentTurn}, charging={isCharging}, launching={launchInProgress}, result={resultShown}, star={starRewardOpen}, ammo={v4Board?.Ammo ?? -1}.", this);
                return;
            }
            Debug.Log("[V4Launch] Charge started.", this);
            isCharging = true;
            chargeValue = 0f;
            if (useV4FullscreenGameplay)
            {
                v4BattleUi?.SetLaunchCharge(true);
                UpdateV4Input();
                return;
            }
            uiView.SetCharge(0f, true);
            battleUiV2?.SetLauncherCharge(0f);
        }

        private void SetLauncherLoaded(bool visible, string kind)
        {
            if (Board != null) Board.SetLauncherLoaded(visible, kind);
            battleUiV2?.SetLauncherLoadedVisual(visible);
        }

        private void ReleaseLaunch()
        {
            if (!isCharging) return;
            isCharging = false;
            float charge = launchPhysics.GetChargePercent(chargeValue);
            // Start the visual recovery and the existing Rigidbody2D launch on the same frame.
            // The loaded UI marble is hidden by Fire; all post-release movement is physics-driven.
            if (useV4FullscreenGameplay) v4BattleUi?.SetLaunchCharge(false);
            else battleUiV2?.BeginLauncherReleaseAnimation();
            Fire(charge);
            if (useV4FullscreenGameplay && v4Board != null && v4Board.IsBoardResolved)
                v4Board.SetLauncherTravel(0f);
        }

        private void Fire(float charge)
        {
            if (useV4FullscreenGameplay)
            {
                FireV4(charge);
                return;
            }
            if (!CanLaunchPlayerMarble) return;
            CurrentTurn = CombatTurn.PlayerLaunch;
            launchInProgress = true;
            enteredPlayfield = false;
            launchWatchTime = 0f;
            launchCompletionQueued = false;
            splitSpawnPending = false;
            ShotsUsed++;
            totalPlayerLaunches++;
            starRewardClaimed = false;
            starRewardPending = false;
            launchSplitPending = MarbleCatalog.Get(selectedKind).CanSplit;
            ActiveMarbleCount = 0;
            Score.BeginLaunch(CombatBalanceConfig.PlayerBaseAttack, CombatBalanceConfig.BaseCollisionDamage + effects.CollisionBonus);
            resolvedDefenseVolleyProjectiles = 0;
            queuedDefenseVolleyProjectiles = 0;
            defenseVolleyLaunchSequence = 0;
            defenseVolleyQueueGeneration++;
            triggerManager?.BeginPlayerLaunch();
            behaviorStats?.RecordLaunch(selectedKind, charge);
            var impulse = launchPhysics.EvaluateImpulse(charge);
            SetLauncherLoaded(false, selectedKind);
            if (SpawnMarble(selectedKind, PinballBoard.LaunchOrigin, Vector2.up * impulse, launchSplitPending) == null)
            {
                RecoverFromMarbleSpawnFailure("玩家弹珠生成失败");
                return;
            }
            uiView.SetLaunchLabel($"发射中\n{Mathf.RoundToInt(charge)}% 力度");
            uiView.SetBoardHint($"弹射力度 {Mathf.RoundToInt(charge)}%，弹珠沿右侧独立通道上行……");
            UpdateHud();
            UpdateButtons();
        }

        private void FireV4(float charge)
        {
            if (v4Board == null || !CanLaunchPlayerMarble)
            {
                Debug.LogWarning("[V4Launch] Launch blocked: board or player-input state is unavailable.", this);
                return;
            }
            LaunchV4(Mathf.Clamp01(charge / 100f), false);
        }

        private void LaunchV4(float normalizedCharge, bool rapid)
        {
            Debug.Log($"[V4Launch] Releasing charge {normalizedCharge:P0}; ammo before launch {v4Board.Ammo}.", this);
            CurrentTurn = CombatTurn.PlayerLaunch;
            launchInProgress = true;
            if (!v4Board.TryLaunchCharged(selectedKind, normalizedCharge, out _, rapid))
            {
                Debug.LogWarning("[V4Launch] Spawn failed; restoring player input.", this);
                v4BattleUi.CancelRapidFire();
                launchInProgress = !v4Board.IsBoardResolved;
                CurrentTurn = launchInProgress ? CombatTurn.PlayerLaunch : CombatTurn.PlayerInput;
                UpdateV4Input();
                return;
            }
            rapidNextShot = Time.time + Mathf.Max(V4ReloadDuration, v4Settings.rapidIntervalSeconds);
            v4StartedBattle = true;
            if (level?.Continuous == true) v4Run?.MarkShotStarted();
            ActiveMarbleCount = v4Board.UnresolvedMarbleCount;
            Debug.Log($"[V4Launch] Marble spawned; active={ActiveMarbleCount}, ammo remaining={v4Board.Ammo}.", this);
            uiView.SetBoardHint(GameText.Format("V4 发射：{0}% 蓄力，弹药剩余 {1}", Mathf.RoundToInt(normalizedCharge * 100f), v4Board.Ammo));
            UpdateV4Input();
        }

        private void EvaluateV4Outcome()
        {
            if (!isActiveAndEnabled || v4Board == null || resultShown || v4OutcomeQueued) return;
            ActiveMarbleCount = v4Board.UnresolvedMarbleCount;
            if (v4ModalPaused || !v4Board.IsBoardResolved) return;
            v4Board.ResolveChapterShot();
            if (v4Board.AllMonstersDefeated)
            {
                v4OutcomeQueued = true;
                v4BattleUi.SetRapidEnabled(false);
                v4BattleUi.SetPauseAvailable(false);
                StartCoroutine(CompleteV4VictoryAfterSettlement());
                return;
            }
            if (!v4Board.CanSupplyLaunch &&
                (!v4Board.HasPendingCardReward || v4CardPoolExhausted || v4Collection == null || v4Run == null))
            {
                v4OutcomeQueued = true;
                v4BattleUi.SetRapidEnabled(false);
                v4BattleUi.SetPauseAvailable(false);
                StartCoroutine(CompleteV4DefeatAfterSettlement());
                return;
            }
            if (CurrentTurn == CombatTurn.PlayerLaunch)
            {
                v4Board.RefreshRoundSplitSlots();
                v4Board.RelocateRecycleVortex();
                launchInProgress = false;
                CurrentTurn = CombatTurn.PlayerInput;
                if (!v4Board.LauncherHasMarble && v4Board.CanSupplyLaunch)
                {
                    v4ReloadElapsed = 0f;
                    v4Board.SetLauncherTravel(0f);
                    v4Board.SetReloadProgress(0f);
                }
                v4ReloadPending = true;
                UpdateV4Input();
            }
        }

        private IEnumerator CompleteV4VictoryAfterSettlement()
        {
            yield return new WaitForSecondsRealtime(.25f);
            if (v4Board == null || !v4Board.AllMonstersDefeated || !v4Board.IsBoardResolved)
            {
                v4OutcomeQueued = false;
                UpdateV4Input();
                yield break;
            }
            if (!v4Board.FlushBattleGold())
            {
                v4OutcomeQueued = false;
                uiView.ShowSettlementFeedback(GameText.Tr("关卡结算暂未保存，正在重试。"));
                yield break;
            }
            bool finalLevel = v4LocalLevel == runLevelCount;
            bool saved = level.Continuous ? v4Run.PrepareLevelVictory(level, v4Collection) :
                v4Run?.OpenV4Victory(level, v4Collection) ?? (v4Collection?.CompleteTalentLevel(v4LocalLevel, 0) != false);
            if (!saved)
            {
                v4OutcomeQueued = false;
                uiView.ShowSettlementFeedback(GameText.Tr("关卡结算暂未保存，正在重试。"));
                yield break;
            }

            resultShown = true;
            CurrentTurn = CombatTurn.Result;
            v4Board.SetInventory(v4Board.Ammo, effects.Coins);
            v4BattleUi?.SetInputLocked(true, v4Board.Ammo);
            if (v4Run != null) ContinueV4SettledVictory();
            else if (finalLevel) ShowV4EndResult(true);
            else LevelWon?.Invoke();
        }

        private void ContinueV4SettledVictory()
        {
            if (TryOpenV4CardReward()) return;
            if (level.Continuous)
            {
                ResumeV4FromModal();
                ShowV4EndResult(true);
                return;
            }
            if (!v4Run.V4BossResultPending)
            {
                ShowV4CoreChoice();
                return;
            }

            if (v4Collection?.SetRunCheckpoint(null) == false)
                Debug.LogWarning("[V4] Could not clear the settled Boss checkpoint.", this);
            ResumeV4FromModal();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LogV4CardBattle();
#endif
            v4Run.CompleteLevel(level);
            v4BattleUi.SetCardCharge(v4Board.CardCharge, v4Board.CardChargeRequired, v4Settings.inactiveCardOpacity);
            ShowV4EndResult(true);
        }

        private IEnumerator CompleteV4DefeatAfterSettlement()
        {
            yield return new WaitForSecondsRealtime(.25f);
            if (v4Board == null || !v4Board.IsBoardResolved || v4Board.AllMonstersDefeated || v4Board.CanSupplyLaunch)
            {
                v4OutcomeQueued = false;
                UpdateV4Input();
                yield break;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            int claimedBeforeReset = v4Run?.V4Cards.RewardsClaimed ?? 0;
#endif
            bool saved = v4Board.FlushBattleGold() && (v4Run?.CloseV4Defeat(level, v4Collection, v4StartedBattle) ??
                (v4Collection?.SetRunCheckpoint(null) != false));
            if (!saved)
            {
                v4OutcomeQueued = false;
                uiView.ShowSettlementFeedback(GameText.Tr("出征失败结算暂未保存，正在重试。"));
                yield break;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LogV4CardBattle(claimedBeforeReset);
#endif
            v4Board.SetInventory(0, effects.Coins);
            resultShown = true;
            CurrentTurn = CombatTurn.Result;
            v4BattleUi?.SetInputLocked(true, 0);
            ShowV4EndResult(false);
        }

        private void ShowV4EndResult(bool won)
        {
            GameSettings.Current?.PlayImportantFeedback();
            v4BattleUi.gameObject.SetActive(false);
            uiView.SetLegacyPresentationVisible(true);
            if (level.Continuous)
            {
                bool submitted = false;
                void Confirm()
                {
                    if (submitted || !isActiveAndEnabled || v4Collection.Store.WatchingAd) return;
                    submitted = true;
                    if (!won) RestartRunRequested?.Invoke();
                    else if (v4Run.ConfirmLevelVictory(level, v4Collection)) LevelWon?.Invoke();
                    else
                    {
                        submitted = false;
                        uiView.ShowSettlementFeedback(GameText.IsEnglish ? "Save failed. Please retry." : "结算未保存，请重试。");
                    }
                }
                var gold = v4Run.BattleGold;
                int balance = (int)System.Math.Min(int.MaxValue, (long)v4Collection.Gold + (won ? gold.settlement + gold.talent : 0));
                uiView.ShowResult(won, false, v4Board.Ammo, 0, Confirm, null, Confirm, v4: true,
                    goldSummary: gold.Summary(won, balance), levelId: level.LevelId);
                if (won) OfferVictoryAd(uiView.AddVictoryAd);
                return;
            }
            uiView.ShowResult(won, won, v4Board.Ammo, 0,
                null, null, () => { if (v4Collection?.Store.WatchingAd != true) RestartRunRequested?.Invoke(); }, v4: true,
                goldSummary: v4Run?.BattleGold.Summary(won, v4Collection?.Gold ?? effects.Coins));
            if (won) OfferVictoryAd(uiView.AddVictoryAd);
        }

        private void ShowV4CoreChoice()
        {
            if (v4OpeningChoice != null) return;
            v4OpeningChoice = v4BattleUi.ShowOpeningChoice(v4OpeningMaskOpacity, ChooseV4OpeningCore);
            if (v4Run?.V4CoreRewardPending == true)
            {
                v4OpeningChoice.ShowGoldSummary(v4Run.BattleGold.Summary(true, v4Collection?.Gold ?? effects.Coins));
                OfferVictoryAd(v4OpeningChoice.AddVictoryAd);
            }
            if (v4Collection?.GrowthRank("TALENT_04") == 1)
            {
                if (v4Run.RerolledAtLevel == level.Number) v4OpeningChoice.ApplyReroll(v4Run.BattleSeed);
                else if (!v4Run.CoreRerolled) v4OpeningChoice.AddReroll(() =>
                {
                    if (!v4Board.TrySelectCoreSlot(V4PegKind.Explosion, out _) ||
                        !v4Run.TryRerollCore(v4Collection)) return false;
                    v4OpeningChoice.ApplyReroll(v4Run.BattleSeed);
                    return true;
                });
            }
            PauseV4ForModal();
        }

        private void OfferVictoryAd(Action<string, Func<System.Threading.Tasks.Task<StoreResult>>> add)
        {
            var store = v4Collection?.Store;
            if (store == null || v4Run == null || !resultShown || !v4Board.IsBoardResolved) return;
            string battleId = v4Run.StoreBattleId;
            int fixedGold = v4Run.Progression.goldRewards?.ForResult(level.RewardTier, true) ?? 0;
            if (!store.CanWatchBattle(battleId, fixedGold)) return;
            int bonus = store.BattleBonus(fixedGold);
            add(StoreScreenController.L($"观看领取 +{bonus} 金币", $"Watch for +{bonus} gold"),
                () => this != null && isActiveAndEnabled && resultShown && v4Board.IsBoardResolved
                    ? store.WatchBattleAsync(battleId, fixedGold)
                    : System.Threading.Tasks.Task.FromResult(StoreResult.Unavailable));
        }

        private void ShowV4Preparation()
        {
            v4OpeningChoice = v4BattleUi.ShowOpeningChoice(v4OpeningMaskOpacity, _ => false);
            v4OpeningChoice.ShowPreparation(v4Run.V4CoreInstallations, (index, kind) =>
            {
                if (!v4Run.FinishPreparation(v4Collection, index, kind)) return false;
                v4OpeningChoice.Close();
                v4OpeningChoice = null;
                ResumeV4FromModal();
                if (index >= 0) RetryRequested?.Invoke();
                else if (!TryOpenV4CardReward()) UpdateV4Input();
                return true;
            });
            PauseV4ForModal();
        }

        private void AbandonV4CoreChoice() => RestartRunRequested?.Invoke();

        private bool ChooseV4OpeningCore(V4PegKind kind)
        {
            if (v4OpeningChoice == null || v4Run == null || v4Board.CoreRestoreFailed ||
                (resultShown && v4Collection?.Store.WatchingAd == true)) return false;
            if (!v4Board.TrySelectCoreSlot(kind, out var installation))
            {
                v4OpeningChoice.ShowError("没有可用的安全核心柱槽位，请检查槽位配置。", AbandonV4CoreChoice);
                return false;
            }

            bool advance = v4Run.V4CoreRewardPending;
            if (!v4Run.AddV4Core(level, installation, v4Collection, Mathf.Max(1, v4Settings.startingAmmo)))
            {
                v4OpeningChoice.ShowError("核心柱选择未保存，请重试。", AbandonV4CoreChoice);
                return false;
            }

            v4Board.InstallCore(installation);
            v4OpeningChoice.Close();
            v4OpeningChoice = null;
            ResumeV4FromModal();
            if (advance)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                LogV4CardBattle();
#endif
                LevelWon?.Invoke();
            }
            else if (!TryOpenV4CardReward()) UpdateV4Input();
            return true;
        }

        private bool CanPauseLevel => isActiveAndEnabled && level?.Continuous == true &&
            v4Run?.ActiveLevel == level && v4Board != null && !v4ModalPaused && !resultShown &&
            !v4OutcomeQueued && !v4CardRewardOpen && !v4Run.AwaitingConfirmation &&
            !(v4Board.IsBoardResolved && (v4Board.AllMonstersDefeated || !v4Board.CanSupplyLaunch || HasOfferableV4CardReward));

        private void OpenPauseMenu()
        {
            if (!CanPauseLevel) return;
            v4PauseOpen = true;
            PauseV4ForModal();
            // Cancel only an uncommitted press. A release behind the modal must never fire.
            if (isCharging)
            {
                isCharging = false;
                chargeValue = 0;
                v4BattleUi.SetLaunchCharge(false);
                v4Board.SetLauncherTravel(0f);
            }
            v4BattleUi.SetInputLocked(true, 0);
            v4BattleUi.SetPauseAvailable(false);
            v4BattleUi.SetPauseVisible(true);
        }

        private void ContinueFromPause()
        {
            if (!v4PauseOpen || !isActiveAndEnabled) return;
            v4PauseOpen = false;
            v4BattleUi.SetPauseVisible(false);
            ResumeV4FromModal();
            UpdateV4Input();
        }

        private void LeavePausedLevel(bool restart)
        {
            if (!v4PauseOpen || !isActiveAndEnabled) return;
            Action navigate = restart ? RetryRequested : RestartRunRequested;
            if (navigate == null || !v4Board.FlushBattleGold() || !v4Run.ResetLevelCheckpoint(level, v4Collection))
            {
                v4BattleUi.ShowPauseSaveError();
                return;
            }
            v4ChargeCheckpointDirty = false;
            v4PauseOpen = false;
            // Detach the old board before the next attempt shares the run's card state.
            v4Board.Dispose();
            ResumeV4FromModal();
            navigate();
        }

        private void PauseV4ForModal()
        {
            if (v4ModalPaused) return;
            v4BattleUi.SetRapidEnabled(false);
            v4TimeScaleBeforeModal = Time.timeScale;
            v4ModalPaused = true;
            Time.timeScale = 0f;
            if (v4Board?.Root == null) return;
            foreach (var effect in v4Board.Root.GetComponentsInChildren<UnityEngine.VFX.VisualEffect>())
            {
                if (effect.pause) continue;
                pausedEffects.Add(effect);
                effect.pause = true;
            }
        }

        private void ResumeV4FromModal()
        {
            if (!v4ModalPaused) return;
            v4ModalPaused = false;
            Time.timeScale = v4TimeScaleBeforeModal;
            foreach (var effect in pausedEffects)
                if (effect != null) effect.pause = false;
            pausedEffects.Clear();
        }

        private void RequestV4CardReward()
        {
            if (v4ModalPaused || v4OutcomeQueued || resultShown || v4Board == null ||
                (v4Board.AllMonstersDefeated && v4Board.IsBoardResolved)) return;
            TryOpenV4CardReward();
        }

        private bool HasOfferableV4CardReward => v4Board.HasPendingCardReward &&
            !v4CardPoolExhausted && v4Collection != null && v4Run != null;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private int v4ShortCardOffers, v4CardsClaimedOnEntry;
        private void LogV4CardBattle(int? claimedBeforeReset = null)
        {
            int total = claimedBeforeReset ?? v4Run?.V4Cards.RewardsClaimed ?? 0;
            Debug.Log($"[V4CardBattle] stage={v4LocalLevel} gainedUnits={v4Board.BattleChargeUnits} " +
                $"cardsEarned={total - v4CardsClaimedOnEntry} pending={v4Board.PendingCardRewards} " +
                $"offersBelowThree={v4ShortCardOffers} runCardsEarned={total}", this);
        }
#endif

        private bool TryOpenV4CardReward()
        {
            if (v4Board == null || v4CardRewardOpen || v4OpeningChoice != null || v4CardPoolExhausted ||
                v4Collection == null || v4Run == null || !v4Board.IsBoardResolved ||
                !v4Board.HasPendingCardReward) return false;

            FlushV4CardCheckpoint();
            v4CardOffers = v4Run.V4Cards.Draw(v4Collection, v4CardRandom, v4Board.GetCardEligibility());
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (v4CardOffers.Length < 3) v4ShortCardOffers++;
            Debug.Log($"[V4CardOffer] stage={v4LocalLevel} candidates={v4CardOffers.Length} pending={v4Board.PendingCardRewards}", this);
#endif
            if (v4CardOffers.Length == 0)
            {
                v4CardPoolExhausted = true;
                uiView.ShowSettlementFeedback(GameText.Tr("本场没有可选强化，卡牌充能已保留"));
                UpdateV4Input();
                return false;
            }

            v4CardRewardOpen = true;
            if (isCharging) v4Board.SetLauncherTravel(0f);
            isCharging = false;
            v4BattleUi.SetLaunchCharge(false);
            PauseV4ForModal();
            v4BattleUi.ShowCards(v4CardOffers);
            UpdateV4Input();
            return true;
        }

        private void ChooseV4Card(V4ShopCard card)
        {
            if (!v4CardRewardOpen || v4CardOffers == null || System.Array.IndexOf(v4CardOffers, card) < 0 ||
                !v4Board.IsBoardResolved || !v4Board.HasPendingCardReward) return;

            var cards = v4Run.V4Cards;
            var previousRanks = cards.CaptureRanks();
            bool previousExtraChoice = cards.ExtraChoicePending;
            int previousClaims = cards.RewardsClaimed;
            long previousCharge = cards.ChargeUnits;
            long previousThreshold = cards.ChargeThresholdUnits;
            int previousAmmo = v4Board.Ammo;
            if (!cards.ClaimReward(card)) return;
            v4Board.ApplyShopCardImmediate(card);
            v4Board.TryConsumeCardCharge();
            if (!v4Run.SaveV4CardProgress(v4Collection))
            {
                cards.RestoreRanks(previousRanks, v4Collection.Catalog, previousExtraChoice);
                cards.RewardsClaimed = previousClaims;
                cards.SetChargeThreshold(previousThreshold);
                cards.RestoreChargeUnits(previousCharge);
                v4Board.SetInventory(previousAmmo, effects.Coins);
                v4BattleUi.SetCardCharge(v4Board.CardCharge, v4Board.CardChargeRequired, v4Settings.inactiveCardOpacity);
                uiView.ShowSettlementFeedback(GameText.Tr("卡牌奖励未保存，请重试"));
                return;
            }
            v4ChargeCheckpointDirty = false;
            v4CardOffers = null;
            v4CardRewardOpen = false;
            v4BattleUi.HideCards();
            uiView.ShowSettlementFeedback(GameText.Format("已获得强化：{0}", GameText.Tr(card.name)));
            if (resultShown || v4Board.HasPendingCardReward)
                StartCoroutine(ContinueV4CardRewardsNextFrame());
            else FinishV4CardRewards();
        }

        private void FlushV4CardCheckpoint()
        {
            if (!v4ChargeCheckpointDirty || v4Run == null || v4Run.ActiveLevel != level) return;
            v4ChargeCheckpointDirty = false;
            if (!v4Run.SaveV4CardProgress(v4Collection))
                Debug.LogWarning("[V4] Could not save current card charge or reward progress.", this);
        }

        private IEnumerator ContinueV4CardRewardsNextFrame()
        {
            // A mouse release can be delivered by both Toolkit and the input fallback.
            yield return null;
            if (!TryOpenV4CardReward()) FinishV4CardRewards();
        }

        private void FinishV4CardRewards()
        {
            if (resultShown)
            {
                ContinueV4SettledVictory();
                return;
            }
            ResumeV4FromModal();
            UpdateV4Input();
            EvaluateV4Outcome();
        }

        private Marble SpawnMarble(string kind, Vector2 position, Vector2 velocity, bool canSplit,
            int startingScore = 0, float childCollisionMultiplier = 1f, bool useLauncherGuide = true)
        {
            try
            {
                if (Board == null) throw new InvalidOperationException("PinballBoard is unavailable.");
                Marble marble = Board.SpawnMarble(kind, position, velocity, canSplit, childCollisionMultiplier, useLauncherGuide);
                if (marble == null) throw new InvalidOperationException($"PinballBoard returned no marble for kind '{kind}'.");
                marble.ConfigureRecovery(marbleRecovery);
                marble.BumperHit += OnBumperHit;
                marble.SplitRequested += OnSplitRequested;
                marble.Settled += OnMarbleSettled;
                ActiveMarbleCount++;
                ActiveScore.RegisterMarble(marble.GetInstanceID(), startingScore);
                return marble;
            }
            catch (Exception exception)
            {
                Debug.LogError($"Failed to spawn {kind} marble at {position}: {exception}", this);
                return null;
            }
        }

        private void RecoverFromMarbleSpawnFailure(string reason)
        {
            Board?.DestroyAllMarbles();
            ActiveMarbleCount = 0;
            launchInProgress = false;
            enteredPlayfield = false;
            launchWatchTime = 0f;
            launchCompletionQueued = false;
            splitSpawnPending = false;
            launchSplitPending = false;
            isCharging = false;
            chargeValue = 0f;
            ActiveScore.BeginLaunch();
            uiView.SetCharge(0f, false);
            battleUiV2?.SetLauncherCharge(0f);
            uiView.ShowSettlementFeedback(reason + "，本次发射已取消。");
            Debug.LogWarning(reason + "；已释放发射锁定且未结算伤害、奖励或敌方倒计时。", this);

            if (CurrentTurn == CombatTurn.PlayerLaunch) ShotsUsed = Mathf.Max(0, ShotsUsed - 1);
            RestorePlayerTurn();
        }

        private void OnBumperHit(Marble marble, int points)
        {
            Bumper2D bumper = marble.LastBumperHit;
            bool isPlayerLaunch = CurrentTurn == CombatTurn.PlayerLaunch;
            bool isNormalBumper = bumper != null && bumper.Trigger == null;
            var collisionDamage = CombatBalanceConfig.BaseCollisionDamage + (CurrentTurn == CombatTurn.EnemyAttack ? 0f : effects.CollisionBonus);
            var attackMultiplier = marble.GetCollisionAttackMultiplier();
            points = Mathf.RoundToInt(collisionDamage * attackMultiplier);
            // The score manager caps effective collisions.  Only show a damage popup when this
            // contact will actually contribute attack, rather than presenting non-awarded damage.
            bool awardsDamage = isNormalBumper && ActiveScore.EffectiveCollisionCount < CombatBalanceConfig.MaximumEffectiveCollisions;
            if (isNormalBumper)
                ActiveScore.AddBumperScore(marble.GetInstanceID(), attackMultiplier);
            if (isPlayerLaunch && isNormalBumper)
                behaviorStats?.RecordBumperHit(marble.Definition.Id, bumper.SlotId);
            if (awardsDamage)
                battleUiV2?.ShowCollisionDamage(points, marble.LastBumperHitPosition);
            if (awardsDamage && isPlayerLaunch && useDefenseVolleyPrototype)
                QueueDefenseVolleyProjectiles(1, false);
            // Special triggers have their own per-launch execution budget.  Do not couple that
            // budget to the normal-collision score cap: a valid special bumper still needs to
            // provide its immediate feedback after normal damage has stopped accumulating.
            if (isPlayerLaunch)
                ApplyTriggerResolution(triggerManager?.Execute(bumper));
            var attacker = CurrentTurn == CombatTurn.EnemyAttack ? "怪物弹珠" : "碰撞柱";
            uiView.SetBoardHint(awardsDamage
                ? $"{attacker} +1，本次暂计 {ActiveScore.PendingPreview()}"
                : $"{attacker} 命中，本次暂计 {ActiveScore.PendingPreview()}");
            if (awardsDamage) uiView.ShowHitFeedback("碰撞 +1");
            UpdateHud();
        }

        private void ApplyTriggerResolution(TriggerResolution resolution)
        {
            if (resolution == null) return;
            if (resolution.Source != null) behaviorStats?.RecordSpecialTrigger(resolution.Source.SlotId);
            bool appliedAnyDamage = false;
            foreach (TriggerDamageEvent damage in resolution.DamageEvents)
            {
                // A launched marble may continue colliding after an earlier special effect
                // defeats the enemy. Keep those physical collisions and trigger visuals, but
                // never apply further HP loss or claim a healing reward from a dead target.
                if (IsDefenseVolleyWaveDefeated()) break;
                int appliedDamage = ApplyImmediateEnemyDamage(damage.Amount, out bool defeatedTarget);
                if (appliedDamage <= 0) continue;
                appliedAnyDamage = true;
                battleUiV2?.ShowSpecialTriggerDamage(appliedDamage, damage.Position, damage.Color);
                battleUiV2?.ShowEnemyHealthChange(-appliedDamage);
                if (defeatedTarget)
                    uiView.ShowSettlementFeedback("特殊触发器击破目标，炮塔切换下一目标");
            }
            if (resolution.Healing > 0 && appliedAnyDamage)
            {
                int healthBefore = effects.CurrentHealth;
                effects.Heal(resolution.Healing);
                Combat.SetPlayerHealth(effects.CurrentHealth);
                battleUiV2?.ShowPlayerHealthChange(effects.CurrentHealth - healthBefore);
            }
            if (resolution.AddedBurnStacks > 0 && !IsDefenseVolleyWaveDefeated())
                uiView.ShowHitFeedback($"燃烧 {triggerManager.BurnStacks} 层");
            if (resolution.ChainTarget != null)
                uiView.ShowHitFeedback("连锁触发 " + resolution.ChainTarget.Trigger.DisplayName);
            UpdateHud();
        }

        private bool IsDefenseVolleyWaveDefeated()
        {
            return useDefenseVolleyPrototype && defenseVolleyState != null
                ? defenseVolleyState.AllDefeated
                : Combat.CurrentHealth <= 0;
        }

        private int ApplyImmediateEnemyDamage(int amount, out bool defeatedTarget)
        {
            defeatedTarget = false;
            if (!useDefenseVolleyPrototype || defenseVolleyState == null)
                return Combat.ApplyImmediateEnemyDamage(amount);

            int appliedDamage = defenseVolleyState.ApplyProjectile(amount, out int resolvedTarget, out defeatedTarget);
            if (appliedDamage <= 0) return 0;

            battleUiV2?.FlashDefenseVolleyEnemy(resolvedTarget);
            Combat.SetEnemyHealth(defenseVolleyState.TotalCurrentHealth, defenseVolleyState.TotalMaximumHealth);
            battleUiV2?.UpdateDefenseVolley(defenseVolleyState);
            battleUiV2?.SetDefenseVolleyHud(defenseVolleyState);
            return appliedDamage;
        }

        private void OnSplitRequested(Marble parent)
        {
            if (parent == null || !parent.IsActive) return;
            var position = (Vector2)parent.transform.position;
            var velocity = parent.Body.linearVelocity;
            var parentDefinition = parent.Definition;
            var carriedScore = ActiveScore.DetachMarble(parent.GetInstanceID());
            parent.ConsumeForSplit();
            Board.Forget(parent);
            ActiveMarbleCount = Mathf.Max(0, ActiveMarbleCount - 1);
            splitSpawnPending = true;
            StartCoroutine(SpawnSplitChildren(parentDefinition, position, velocity, carriedScore));
        }

        private IEnumerator SpawnSplitChildren(MarbleDefinition parentDefinition, Vector2 position, Vector2 velocity, int carriedScore)
        {
            yield return new WaitForFixedUpdate();
            var count = 2 + (CurrentTurn == CombatTurn.EnemyAttack ? 0 : effects.ExtraSplitChildren);
            if (resultShown)
            {
                splitSpawnPending = false;
                RecoverOrphanedLaunch();
                yield break;
            }
            if (velocity.magnitude < 3f) velocity = Vector2.down * 5.2f;
            for (var index = 0; index < count; index++)
            {
                var spread = count == 1 ? 0f : Mathf.Lerp(-22f, 22f, (float)index / (count - 1));
                var score = index == 0 ? carriedScore : 0;
                SpawnMarble(parentDefinition.Id, position + new Vector2((index - (count - 1) * .5f) * .13f, 0f), Rotate(velocity, spread), false,
                    score, parentDefinition.SplitChildCollisionMultiplier, false);
            }
            splitSpawnPending = false;
            RecoverOrphanedLaunch();
            uiView.SetBoardHint(CurrentTurn == CombatTurn.EnemyAttack
                ? "怪物弹珠分裂触发！全部子珠结束后统一结算"
                : "分裂触发！母弹珠已变为 2 颗子弹珠，全部结束后统一结算");
            UpdateHud();
        }

        private static Vector2 Rotate(Vector2 value, float degrees)
        {
            var radians = degrees * Mathf.Deg2Rad;
            var sin = Mathf.Sin(radians);
            var cos = Mathf.Cos(radians);
            return new Vector2(value.x * cos - value.y * sin, value.x * sin + value.y * cos);
        }

        private void OnMarbleSettled(Marble marble, float multiplier)
        {
            if (CurrentTurn != CombatTurn.EnemyAttack && !marble.LastSettlementWasSpecial)
                multiplier = effects.ModifyExitMultiplier(multiplier);
            var gained = ActiveScore.SettleMarble(marble.GetInstanceID(), multiplier);
            Board.Forget(marble);
            ActiveMarbleCount = Mathf.Max(0, ActiveMarbleCount - 1);
            uiView.SetBoardHint(CurrentTurn == CombatTurn.EnemyAttack
                ? $"怪物落入 ×{multiplier:0.##} 区域，暂计 +{gained}"
                : $"落入 ×{multiplier:0.##} 区域，暂计 +{gained}");
            uiView.ShowSettlementFeedback($"本颗结算 +{gained}");
            UpdateHud();
            if (ActiveMarbleCount == 0)
                QueueLaunchCompletion();
        }

        private void QueueLaunchCompletion()
        {
            if (launchCompletionQueued || resultShown) return;
            launchCompletionQueued = true;
            StartCoroutine(FinishLaunchAfterDelay());
        }

        private IEnumerator FinishLaunchAfterDelay()
        {
            bool completedNormally = false;
            try
            {
            // Launch completion owns input state, so do not let a scaled wait leave the board
            // permanently locked after its marble has already disappeared.
            yield return new WaitForSecondsRealtime(0.45f);
            launchCompletionQueued = false;
            if (ActiveMarbleCount != 0 || resultShown)
            {
                completedNormally = true;
                yield break;
            }
            CombatTurn completedTurn = CurrentTurn;
            int projectileCollisionCount = completedTurn == CombatTurn.PlayerLaunch && useDefenseVolleyPrototype
                ? Score.EffectiveCollisionCount
                : 0;
            float projectileMultiplier = completedTurn == CombatTurn.PlayerLaunch && useDefenseVolleyPrototype
                ? Score.ExitMultiplier
                : 1f;
            int bonusProjectileCount = completedTurn == CombatTurn.PlayerLaunch && useDefenseVolleyPrototype
                ? Score.PendingProjectileCount()
                : 0;
            var gained = ActiveScore.FinishLaunch();
            launchInProgress = false;
            enteredPlayfield = false;
            splitSpawnPending = false;
            if (completedTurn == CombatTurn.EnemyAttack)
            {
                gained = effects.ModifyEnemyDamage(CombatBalanceConfig.RollEnemyDamage(Config, enemyRandom));
                CombatBalanceConfig.LogShot(Config, "怪物自动", totalPlayerLaunches, EnemyScore.EffectiveCollisionCount, EnemyScore.ExitMultiplier, 0f, 0f, gained, effects.CurrentHealth);
                uiView.SetBoardHint($"怪物弹珠统一结算 +{gained}，正在攻击玩家");
                yield return Combat.PlayEnemyAttack(gained);
                effects.SyncHealth(Combat.PlayerCurrentHealth);
                battleUiV2?.ShowPlayerHealthChange(-Combat.LastAppliedDamage);
                if (Combat.PlayerCurrentHealth <= 0)
                {
                    ShowResult(false);
                    completedNormally = true;
                    yield break;
                }
                if (ShotsUsed >= Config.ShotLimit) ShotsUsed = 0;
                Combat.ResetEnemyCountdown();
                battleUiV2?.ResetEnemyAttackCountdown();
                RestorePlayerTurn();
                completedNormally = true;
                yield break;
            }

            if (useDefenseVolleyPrototype)
            {
                CurrentTurn = CombatTurn.EnemyMove;
                uiView.SetBoardHint($"落槽结算：{projectileCollisionCount} 次有效碰撞 ×{projectileMultiplier:0.##}，补射 {bonusProjectileCount} 颗炮弹");
                if (bonusProjectileCount > 0)
                    uiView.ShowDamageFeedback($"补射 ×{bonusProjectileCount}");
                QueueDefenseVolleyProjectiles(bonusProjectileCount, true);
                yield return WaitForDefenseVolleyQueue();
                if (defenseVolleyState != null && !defenseVolleyState.AllDefeated)
                    battleUiV2?.AdvanceDefenseVolleyEnemies();
                Combat.AdvanceEnemyCountdown();
            }
            else
            {
                var permanentBonus = effects.PermanentDamageBonus;
                var nextBonus = effects.NextAttackBonus;
                gained = effects.ResolvePlayerDamage(gained);
                CombatBalanceConfig.LogShot(Config, selectedKind, totalPlayerLaunches, Score.EffectiveCollisionCount, Score.ExitMultiplier, permanentBonus, nextBonus, gained, effects.CurrentHealth);
                if (effects.DangerousSplit)
                {
                    int healthBefore = effects.CurrentHealth;
                    effects.TakeDamage(5);
                    Combat.SetPlayerHealth(effects.CurrentHealth);
                    battleUiV2?.ShowPlayerHealthChange(effects.CurrentHealth - healthBefore);
                    if (effects.CurrentHealth <= 0)
                    {
                        ShowResult(false);
                        completedNormally = true;
                        yield break;
                    }
                }
                uiView.SetBoardHint($"本次发射统一结算 +{gained}");
                uiView.ShowDamageFeedback($"本次攻击 +{gained}");
                bool enemyWasAlreadyDefeated = Combat.CurrentHealth <= 0;
                if (!enemyWasAlreadyDefeated)
                {
                    CurrentTurn = CombatTurn.EnemyMove;
                    yield return Combat.PlayAttack(gained, ShotsUsed);
                    battleUiV2?.ShowEnemyHealthChange(-Combat.LastAppliedDamage);
                }
                else
                {
                    uiView.ShowSettlementFeedback("特殊碰撞柱已击败怪物，普通碰撞仅保留本次结算记录");
                }
                Color burnColor = Color.clear;
                int burnDamage = !IsDefenseVolleyWaveDefeated() && triggerManager != null
                    ? triggerManager.ConsumeBurnAfterPlayerLaunch(out burnColor)
                    : 0;
                if (burnDamage > 0)
                {
                    int appliedDamage = ApplyImmediateEnemyDamage(burnDamage, out _);
                    if (appliedDamage > 0)
                    {
                        battleUiV2?.ShowSpecialTriggerDamage(appliedDamage, BoardLayout.BoardBounds.center, burnColor);
                        battleUiV2?.ShowEnemyHealthChange(-appliedDamage);
                        uiView.ShowHitFeedback($"燃烧造成 {appliedDamage} 点伤害");
                    }
                }
            }
            if (battleUiV2 != null)
                yield return battleUiV2.AnimateEnemyAttackCountdown(Combat.EnemyCountdownStep, Combat.EnemyCountdownSteps);
            UpdateHud();
            if (starRewardPending)
            {
                starRewardPending = false;
                EnqueueTriggerReward(TriggerRewardContext.StarSlot);
            }
            if (Combat.CurrentHealth <= 0 && (level.Type == BattleLevelType.Normal || level.Type == BattleLevelType.Elite))
                EnqueueTriggerReward(TriggerRewardContext.Victory);
            if (TryOpenNextTriggerReward())
            {
                completedNormally = true;
                yield break;
            }
            if (Combat.CurrentHealth <= 0)
            {
                ShowResult(true);
                completedNormally = true;
                yield break;
            }
            if (Combat.IsEnemyAtPlayer)
                StartCoroutine(BeginEnemyAttack());
            else
                RestorePlayerTurn();
            completedNormally = true;
            }
            finally
            {
                // A UI/animation exception inside this coroutine used to leave CurrentTurn on
                // EnemyMove while no marble existed, which made the launch button look active
                // but permanently reject input.  This is recovery-only and never runs during a
                // normal result, reward, or active-marble path.
                if (!completedNormally && !resultShown)
                    RecoverFromLaunchCompletionFailure();
            }
        }

        private void QueueDefenseVolleyProjectiles(int projectileCount, bool isSupplementary)
        {
            if (defenseVolleyState == null) ConfigureDefenseVolleyPrototype();
            if (defenseVolleyState == null || defenseVolleyState.AllDefeated || projectileCount <= 0) return;

            queuedDefenseVolleyProjectiles += projectileCount;
            defenseVolleyRequests.Enqueue(new DefenseVolleyRequest(projectileCount, isSupplementary));
            defenseVolleyLastProgressTime = Time.unscaledTime;
            if (defenseVolleyQueueRoutine == null)
                defenseVolleyQueueRoutine = StartCoroutine(ProcessDefenseVolleyQueue());
        }

        private IEnumerator ProcessDefenseVolleyQueue()
        {
            try
            {
                while ((defenseVolleyRequests.Count > 0 || activeDefenseVolleyProjectiles > 0) && !resultShown)
                {
                    if (defenseVolleyState == null || defenseVolleyState.AllDefeated)
                    {
                        queuedDefenseVolleyProjectiles = 0;
                        defenseVolleyRequests.Clear();
                        while (activeDefenseVolleyProjectiles > 0) yield return null;
                        yield break;
                    }

                    if (defenseVolleyRequests.Count == 0)
                    {
                        yield return null;
                        continue;
                    }

                    DefenseVolleyRequest request = defenseVolleyRequests.Peek();
                    int maximumConcurrentProjectiles = request.IsSupplementary
                        ? defenseVolley.SupplementaryMaximumSimultaneousProjectiles
                        : defenseVolley.MaximumSimultaneousProjectiles;
                    if (activeDefenseVolleyProjectiles >= maximumConcurrentProjectiles)
                    {
                        yield return null;
                        continue;
                    }

                    int lane = defenseVolleyLaunchSequence % 5 - 2;
                    int verticalLane = defenseVolleyLaunchSequence % 3 - 1;
                    Vector2 spread = new Vector2(lane * defenseVolley.ProjectileTargetSpreadPixels,
                        verticalLane * defenseVolley.ProjectileTargetSpreadPixels * 0.35f);
                    request.RemainingProjectiles--;
                    queuedDefenseVolleyProjectiles = Mathf.Max(0, queuedDefenseVolleyProjectiles - 1);
                    if (request.RemainingProjectiles <= 0)
                        defenseVolleyRequests.Dequeue();
                    defenseVolleyLaunchSequence++;
                    activeDefenseVolleyProjectiles++;
                    defenseVolleyLastProgressTime = Time.unscaledTime;
                    StartCoroutine(ResolveDefenseVolleyProjectile(defenseVolley.ProjectileFlightSeconds, spread, defenseVolleyQueueGeneration));

                    int pacingCount = Mathf.Max(1, queuedDefenseVolleyProjectiles + activeDefenseVolleyProjectiles);
                    float shotInterval = request.IsSupplementary
                        ? defenseVolley.GetSupplementaryShotInterval(pacingCount)
                        : defenseVolley.GetShotInterval(pacingCount);
                    yield return new WaitForSecondsRealtime(shotInterval);
                }
            }
            finally
            {
                defenseVolleyQueueRoutine = null;
            }
        }

        private IEnumerator WaitForDefenseVolleyQueue()
        {
            float elapsed = 0f;
            while (defenseVolleyQueueRoutine != null || queuedDefenseVolleyProjectiles > 0 || activeDefenseVolleyProjectiles > 0)
            {
                elapsed += Time.unscaledDeltaTime;
                if (Time.unscaledTime - defenseVolleyLastProgressTime >= defenseVolley.SettlementProgressTimeoutSeconds)
                {
                    Debug.LogError("Defense volley queue stopped making progress during settlement; cancelling only the unfinished volley so player input can recover.", this);
                    CancelDefenseVolleyQueue();
                    uiView.ShowSettlementFeedback("炮击结算未继续，已安全恢复战斗");
                    break;
                }
                if (elapsed >= defenseVolley.SettlementQueueTimeoutSeconds)
                {
                    Debug.LogError("Defense volley queue timed out during settlement; cancelling only the unfinished volley so rewards can continue.", this);
                    CancelDefenseVolleyQueue();
                    uiView.ShowSettlementFeedback("炮击结算超时，已安全结束未完成炮弹");
                    break;
                }
                yield return null;
            }

            if (defenseVolleyState == null) yield break;
            uiView.SetBoardHint(defenseVolleyState.AllDefeated
                ? $"炮塔完成 {resolvedDefenseVolleyProjectiles} 发扫射，敌方小队已清除"
                : $"炮塔完成 {resolvedDefenseVolleyProjectiles} 发扫射，剩余敌军 {defenseVolleyState.TotalCurrentHealth} HP");
        }

        private void CancelDefenseVolleyQueue()
        {
            defenseVolleyQueueGeneration++;
            queuedDefenseVolleyProjectiles = 0;
            defenseVolleyRequests.Clear();
            activeDefenseVolleyProjectiles = 0;
            if (defenseVolleyQueueRoutine != null)
                StopCoroutine(defenseVolleyQueueRoutine);
            defenseVolleyQueueRoutine = null;
        }

        private IEnumerator ResolveDefenseVolleyProjectile(float flightSeconds, Vector2 spread, int generation)
        {
            try
            {
                if (battleUiV2 != null)
                {
                    yield return battleUiV2.PlayDefenseVolleyShot(() => defenseVolleyState != null ? defenseVolleyState.GetNextLivingEnemyIndex() : -1, flightSeconds, spread);
                }
                else
                {
                    yield return new WaitForSecondsRealtime(flightSeconds);
                }

                if (generation != defenseVolleyQueueGeneration || defenseVolleyState == null || defenseVolleyState.AllDefeated) yield break;
                int appliedDamage = defenseVolleyState.ApplyProjectile(defenseVolley.ProjectileDamage, out int resolvedTarget, out bool defeatedTarget);
                if (appliedDamage <= 0) yield break;

                resolvedDefenseVolleyProjectiles++;
                defenseVolleyLastProgressTime = Time.unscaledTime;
                battleUiV2?.FlashDefenseVolleyEnemy(resolvedTarget);
                Combat.SetEnemyHealth(defenseVolleyState.TotalCurrentHealth, defenseVolleyState.TotalMaximumHealth);
                battleUiV2?.UpdateDefenseVolley(defenseVolleyState);
                battleUiV2?.SetDefenseVolleyHud(defenseVolleyState);
                if (defeatedTarget)
                    uiView.ShowSettlementFeedback($"敌人 {resolvedTarget + 1} 被击破，炮塔切换下一目标");
            }
            finally
            {
                activeDefenseVolleyProjectiles = Mathf.Max(0, activeDefenseVolleyProjectiles - 1);
            }
        }

        private void RecoverFromLaunchCompletionFailure()
        {
            Debug.LogError("Launch completion aborted unexpectedly; restoring player input.", this);
            CancelDefenseVolleyQueue();
            Board?.DestroyAllMarbles();
            ActiveMarbleCount = 0;
            launchInProgress = false;
            enteredPlayfield = false;
            launchWatchTime = 0f;
            launchCompletionQueued = false;
            splitSpawnPending = false;
            launchSplitPending = false;
            isCharging = false;
            chargeValue = 0f;
            CurrentTurn = CombatTurn.PlayerInput;
            uiView.SetCharge(0f, false);
            battleUiV2?.SetLauncherCharge(0f);
            RestorePlayerTurn();
            uiView.ShowSettlementFeedback("本次结算异常已恢复，可继续发射");
        }

        private IEnumerator BeginEnemyAttack()
        {
            if (battleUiV2 != null)
                yield return battleUiV2.PlayEnemyAttackCountdownWarning();
            CurrentTurn = CombatTurn.EnemyAttack;
            isCharging = false;
            chargeValue = 0f;
            uiView.SetCharge(0f, false);
            uiView.SetBoardHint("怪物回合：自动装填普通弹珠……");
            uiView.SetLaunchLabel("怪物回合\n自动发射");
            SetLauncherLoaded(true, "normal");
            UpdateButtons();
            yield return new WaitForSecondsRealtime(0.55f);
            if (resultShown || Combat.PlayerCurrentHealth <= 0) yield break;
            launchInProgress = true;
            enteredPlayfield = false;
            launchWatchTime = 0f;
            launchCompletionQueued = false;
            splitSpawnPending = false;
            ActiveMarbleCount = 0;
            EnemyScore.BeginLaunch(CombatBalanceConfig.PlayerBaseAttack, CombatBalanceConfig.BaseCollisionDamage);
            var charge = launchPhysics.GetAutomaticChargePercent(Mathf.Clamp(0.74f + (float)enemyRandom.NextDouble() * 0.16f - 0.08f, 0.62f, 0.88f));
            var impulse = launchPhysics.EvaluateImpulse(charge);
            SetLauncherLoaded(false, "normal");
            if (SpawnMarble("normal", PinballBoard.LaunchOrigin, Vector2.up * impulse, false) == null)
            {
                RecoverFromMarbleSpawnFailure("怪物弹珠生成失败");
                yield break;
            }
            uiView.SetBoardHint($"怪物自动发射：{Mathf.RoundToInt(charge)}% 力度，弹珠沿右侧通道上行……");
            uiView.SetLaunchLabel("怪物发射中");
            UpdateHud();
            UpdateButtons();
        }

        private void RestorePlayerTurn()
        {
            CurrentTurn = CombatTurn.PlayerInput;
            SetLauncherLoaded(true, selectedKind);
            chargeValue = 0f;
            uiView.SetCharge(0f, false);
            uiView.SetBoardHint("玩家回合：选择弹珠，按住蓄力后发射");
            UpdateHud();
            UpdateButtons();
        }

        private void ResetFailedLaunch()
        {
            if (!launchInProgress || enteredPlayfield) return;
            Debug.LogWarning($"Resetting failed launch after {launchWatchTime:0.00}s with no active launcher marble.", this);
            Board?.DestroyAllMarbles();
            ActiveMarbleCount = 0;
            launchInProgress = false;
            launchWatchTime = 0f;
            launchCompletionQueued = false;
            splitSpawnPending = false;
            if (CurrentTurn == CombatTurn.PlayerLaunch) ShotsUsed = Mathf.Max(0, ShotsUsed - 1);
            ActiveScore.BeginLaunch();
            chargeValue = 0f;
            uiView.SetCharge(0f, false);
            if (CurrentTurn == CombatTurn.EnemyAttack)
            {
                StartCoroutine(BeginEnemyAttack());
                return;
            }
            RestorePlayerTurn();
            uiView.SetBoardHint("弹珠未能成功出仓，本次发射已重置（不消耗次数）");
        }

        private void SettleStalledPlayfieldMarbles()
        {
            if (!launchInProgress || !enteredPlayfield || Board == null) return;
            while (Board.ActiveMarbles.Count > 0)
            {
                Marble marble = Board.ActiveMarbles[0];
                if (marble != null && marble.IsActive) marble.Settle(1f);
                else Board.Forget(marble);
            }

            RecoverOrphanedLaunch();
        }

        private void RecoverOrphanedLaunch()
        {
            // A valid settlement already queued FinishLaunchAfterDelay.  Do not repeatedly
            // re-enter recovery while that coroutine owns the turn and is about to run the
            // volley / reward sequence.
            if (!launchInProgress || launchCompletionQueued || splitSpawnPending || Board == null) return;
            if (GetActiveBoardMarbleCount() > 0) return;

            Debug.LogWarning("Playfield marble ended without a settlement callback; completing the current launch safely.", this);

            while (Board.ActiveMarbles.Count > 0)
                Board.Forget(Board.ActiveMarbles[0]);

            // Normal marble exits call OnMarbleSettled. Reaching here means an interrupted
            // split or destroyed marble skipped that callback, so finish this launch once.
            ActiveMarbleCount = 0;
            QueueLaunchCompletion();
        }

        private int GetActiveBoardMarbleCount()
        {
            if (Board == null) return 0;
            int activeCount = 0;
            foreach (Marble marble in Board.ActiveMarbles)
                if (marble != null && marble.IsActive)
                    activeCount++;
            return activeCount;
        }

        private void ShowResult(bool success)
        {
            if (success && level != null && (level.Type == BattleLevelType.Normal || level.Type == BattleLevelType.Elite))
            {
                PrepareVictoryTriggerReward();
                EnqueueTriggerReward(TriggerRewardContext.Victory);
                TryOpenNextTriggerReward();
                return;
            }

            battleUiV2?.SetLauncherCharge(0f);
            resultShown = true;
            starRewardPending = false;
            starRewardOpen = false;
            starTriggerRewardUi?.Hide();
            starCoreSelectionUi?.Hide();
            CurrentTurn = CombatTurn.Result;
            launchInProgress = false;
            SetLauncherLoaded(false, selectedKind);
            UpdateButtons();
            resultPrimaryHandled = false;
            resultPrimaryAction = success
                ? (level.Type == BattleLevelType.Boss ? RestartRunRequested : LevelWon)
                : RetryRequested;
            uiView.SetLegacyPresentationVisible(true);
            if (battleUiV2 != null) battleUiV2.gameObject.SetActive(false);
            uiView.ShowResult(success, level.Type == BattleLevelType.Boss, Score.TotalScore, Config.TargetScore,
                InvokeResultPrimaryAction, () => RetryRequested?.Invoke(), () => RestartRunRequested?.Invoke());
        }

        /// <summary>
        /// The visible result panel is UGUI while the battle surface is UI Toolkit. Route the
        /// primary result action through the authored UGUI button rectangle as a backup when a
        /// Toolkit panel consumes a pointer event before the UGUI Button receives it.
        /// </summary>
        private void HandleResultPointerFallback()
        {
            if (Input.GetMouseButtonDown(0) && uiView != null &&
                uiView.IsPointerOverVictoryPrimaryButton(Input.mousePosition))
                InvokeResultPrimaryAction();
        }

        private void InvokeResultPrimaryAction()
        {
            if (resultPrimaryHandled) return;
            resultPrimaryHandled = true;
            resultPrimaryAction?.Invoke();
        }

        private void UpdateHud()
        {
            if (Config == null) return;
            Combat.SetHudState(Score.TotalScore, Score.PendingPreview(), Config.ShotLimit - ShotsUsed);
            // Normal launches reduce CurrentHealth through Combat.PlayAttack.  Recomputing it
            // from Score.TotalScore here would erase special-trigger damage that was applied
            // immediately during the marble's motion.
            uiView.SetEffectStatus(effects.StatusText);
            if (battleUiV2 != null)
            {
                battleUiV2.SetPlayerHealth(Combat.PlayerCurrentHealth, Combat.PlayerMaxHealth);
                if (useDefenseVolleyPrototype && defenseVolleyState != null)
                    battleUiV2.SetDefenseVolleyHud(defenseVolleyState);
                else
                    battleUiV2.SetEnemyHealth(Combat.CurrentHealth, Combat.MaxHealth);
                battleUiV2.SetAttackPreview(Score.PendingPreview());
            }
        }

        private void UpdateButtons()
        {
            if (Config == null) return;
            var disabled = CurrentTurn != CombatTurn.PlayerInput || launchInProgress || resultShown || starRewardOpen;
            uiView.SetControls(selectedKind, disabled, CanLaunchPlayerMarble);
            if (battleUiV2 != null)
                battleUiV2.SetControls(selectedKind, disabled, CanLaunchPlayerMarble, canSwitchMarbles);
            if (CurrentTurn == CombatTurn.PlayerInput && !launchInProgress)
                uiView.SetLaunchLabel("按住蓄力\n松开发射");
        }

        private ScoreManager ActiveScore => CurrentTurn == CombatTurn.EnemyAttack ? EnemyScore : Score;

        private void OnStarEntered(Marble marble)
        {
            if (CurrentTurn == CombatTurn.EnemyAttack || starRewardClaimed) return;
            starRewardClaimed = true;
            starRewardPending = true;
            uiView.ShowSettlementFeedback("★ 已获得特殊触发器奖励，等待本次弹珠全部结算");
        }

        private void ShowStarTriggerReward()
        {
            EnqueueTriggerReward(TriggerRewardContext.StarSlot);
            TryOpenNextTriggerReward();
        }

        private void EnqueueTriggerReward(TriggerRewardContext context)
        {
            if (context == TriggerRewardContext.None || context == triggerRewardContext) return;
            foreach (TriggerRewardContext queued in pendingTriggerRewards)
                if (queued == context)
                    return;
            pendingTriggerRewards.Enqueue(context);
        }

        private bool TryOpenNextTriggerReward()
        {
            if (starRewardOpen || pendingTriggerRewards.Count == 0) return false;
            TriggerRewardContext context = pendingTriggerRewards.Dequeue();
            if (context == TriggerRewardContext.Victory)
                PrepareVictoryTriggerReward();
            ShowTriggerReward(context);
            return true;
        }

        private void PrepareVictoryTriggerReward()
        {
            if (resultShown) return;
            battleUiV2?.SetLauncherCharge(0f);
            resultShown = true;
            CurrentTurn = CombatTurn.Result;
            launchInProgress = false;
            SetLauncherLoaded(false, selectedKind);
            UpdateButtons();
            uiView.SetLegacyPresentationVisible(false);
            if (battleUiV2 != null) battleUiV2.gameObject.SetActive(false);
            victoryTriggerRewardCompleted = CompleteVictoryTriggerReward;
        }

        private void ShowTriggerReward(TriggerRewardContext context)
        {
            if (triggerManager == null || (!triggerManager.CanInstall && !triggerManager.HasUpgradeableInstalledTrigger))
            {
                int coins = TriggerCatalog.Tuning.FullBoardStarCoinReward;
                effects.AddCoins(coins);
                starRewardPending = false;
                uiView.ShowSettlementFeedback(context == TriggerRewardContext.Victory
                    ? $"关卡奖励：触发器已满，获得 {coins} 金币"
                    : $"★ 触发器已满，获得 {coins} 金币");
                CompleteTriggerReward(context);
                return;
            }

            // Star and normal/elite victory rewards share the opening core-selection surface.
            // It deliberately excludes Chain and keeps each reward context's existing install
            // and completion flow separate.
            if (triggerManager.CanInstall)
            {
                StartCoroutine(OpenCoreSelectionWhenReady(context));
                return;
            }

            triggerRewardIsUpgrade = !triggerManager.CanInstall;
            var offers = TriggerCatalog.PickRewardDistinct(3, System.Guid.NewGuid().GetHashCode(), new[] { firstMarble.Id, secondMarble.Id }, behaviorStats,
                definition => !triggerRewardIsUpgrade || triggerManager.CanUpgrade(definition.Id));
            if (offers.Count != 3)
            {
                int coins = TriggerCatalog.Tuning.FullBoardStarCoinReward;
                effects.AddCoins(coins);
                starRewardPending = false;
                uiView.ShowSettlementFeedback($"没有足够的可升级特殊柱，获得 {coins} 金币");
                CompleteTriggerReward(context);
                return;
            }
            StartCoroutine(OpenTriggerRewardWhenReady(context, offers));
        }

        private IEnumerator OpenCoreSelectionWhenReady(TriggerRewardContext context)
        {
            System.Collections.Generic.List<TriggerDefinition> offers = new System.Collections.Generic.List<TriggerDefinition>
            {
                TriggerCatalog.Get(TriggerId.Explosion),
                TriggerCatalog.Get(TriggerId.Lightning),
                TriggerCatalog.Get(TriggerId.Burn),
                TriggerCatalog.Get(TriggerId.Lifesteal)
            };

            float elapsed = 0f;
            while ((context == TriggerRewardContext.Victory || !resultShown) && elapsed < TriggerRewardUiReadyTimeout)
            {
                if (starCoreSelectionUi != null && starCoreSelectionUi.TryInitialize(offers, OnStarCoreChosen, showOpeningHeader: false))
                {
                    starRewardOpen = true;
                    triggerRewardContext = context;
                    triggerRewardIsUpgrade = false;
                    UpdateButtons();
                    uiView.SetBoardHint(context == TriggerRewardContext.Victory
                        ? "关卡胜利：选择一个特殊触发器，系统会随机安装到普通碰撞柱"
                        : "★ 奖励：选择一个特殊触发器，系统会随机安装到普通碰撞柱");
                    yield break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Debug.LogError("Core-selection reward UI was unavailable after its panel was ready. Awarding the configured fallback coins instead.");
            int coins = TriggerCatalog.Tuning.FullBoardStarCoinReward;
            effects.AddCoins(coins);
            starRewardPending = false;
            uiView.ShowSettlementFeedback(context == TriggerRewardContext.Victory
                ? $"关卡奖励界面未能打开，获得 {coins} 金币"
                : $"★ 奖励界面未能打开，获得 {coins} 金币");
            CompleteTriggerReward(context);
        }

        private void OnStarCoreChosen(TriggerId triggerId)
        {
            OnTriggerRewardChosen(TriggerCatalog.Get(triggerId));
        }

        private IEnumerator OpenTriggerRewardWhenReady(TriggerRewardContext context, System.Collections.Generic.IReadOnlyList<TriggerDefinition> offers)
        {
            float elapsed = 0f;
            while ((context == TriggerRewardContext.Victory || !resultShown) && elapsed < TriggerRewardUiReadyTimeout)
            {
                if (starTriggerRewardUi != null && starTriggerRewardUi.TryInitialize(offers, OnTriggerRewardChosen, triggerRewardIsUpgrade))
                {
                    starRewardOpen = true;
                    triggerRewardContext = context;
                    UpdateButtons();
                    uiView.SetBoardHint(context == TriggerRewardContext.Victory
                        ? triggerRewardIsUpgrade ? "关卡胜利：选择一个特殊柱升级至更高等级" : "关卡胜利：选择一个特殊触发器，系统会随机安装到普通碰撞柱"
                        : triggerRewardIsUpgrade ? "★ 选择一个特殊柱升级至更高等级" : "★ 选择一个特殊触发器，系统会随机安装到普通碰撞柱");
                    yield break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Debug.LogError("Star trigger reward UI was unavailable after its panel was ready. Awarding the configured fallback coins instead.");
            int coins = TriggerCatalog.Tuning.FullBoardStarCoinReward;
            effects.AddCoins(coins);
            starRewardPending = false;
            uiView.ShowSettlementFeedback(context == TriggerRewardContext.Victory
                ? $"关卡奖励界面未能打开，获得 {coins} 金币"
                : $"★ 奖励界面未能打开，获得 {coins} 金币");
            CompleteTriggerReward(context);
        }

        private void OnTriggerRewardChosen(TriggerDefinition definition)
        {
            if (!starRewardOpen || definition == null) return;
            TriggerRewardContext context = triggerRewardContext;
            starRewardOpen = false;
            starRewardPending = false;
            triggerRewardContext = TriggerRewardContext.None;
            if (triggerRewardIsUpgrade)
            {
                if (triggerManager.TryUpgrade(definition.Id, out InstalledTrigger upgraded))
                    uiView.ShowSettlementFeedback($"升级 {definition.DisplayName} 至 Lv.{upgraded.Level}：{upgraded.SlotId}");
                else uiView.ShowSettlementFeedback("没有可升级的特殊柱，未获得升级");
            }
            else if (triggerManager.TryInstallSmart(definition.Id, behaviorStats, new[] { firstMarble.Id, secondMarble.Id }, out Bumper2D bumper))
                uiView.ShowSettlementFeedback($"安装 {definition.DisplayName}：{bumper.SlotId}");
            else uiView.ShowSettlementFeedback("没有可替换的普通碰撞柱，未安装触发器");
            triggerRewardIsUpgrade = false;
            UpdateHud();
            CompleteTriggerReward(context);
        }

        private void CompleteTriggerReward(TriggerRewardContext context)
        {
            if (TryOpenNextTriggerReward()) return;
            if (context == TriggerRewardContext.Victory)
            {
                Action completed = victoryTriggerRewardCompleted;
                victoryTriggerRewardCompleted = null;
                completed?.Invoke();
                return;
            }
            ResumeAfterStarReward();
        }

        private void CompleteVictoryTriggerReward()
        {
            VictoryTriggerRewardCompleted?.Invoke();
        }

        private void ResumeAfterStarReward()
        {
            if (resultShown) return;
            if (Combat.CurrentHealth <= 0)
            {
                ShowResult(true);
                return;
            }
            if (Combat.IsEnemyAtPlayer)
                StartCoroutine(BeginEnemyAttack());
            else
                RestorePlayerTurn();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) v4BattleUi?.CancelRapidFire();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                v4BattleUi?.CancelRapidFire();
                FlushV4CardCheckpoint();
            }
        }

        private void OnDisable()
        {
            FlushV4CardCheckpoint();
            v4PauseOpen = false;
            ResumeV4FromModal();
        }

        private void OnDestroy()
        {
            v4OpeningChoice?.Close();
            ResumeV4FromModal();
            v4Board?.Dispose();
            Board?.Dispose();
            if (playfieldCaptureCamera != null) Destroy(playfieldCaptureCamera.gameObject);
            if (playfieldRenderTexture != null)
            {
                playfieldRenderTexture.Release();
                Destroy(playfieldRenderTexture);
            }
        }

        private void ConfigurePlayfieldCamera()
        {
            if (Camera.main == null || (Board == null && v4Board == null)) return;

            EnsurePlayfieldRenderTexture();
            EnsurePlayfieldCaptureCamera(Camera.main);
            Bounds bounds = v4Board != null ? v4Board.CaptureBounds : Board.PlayfieldBounds;
            playfieldCaptureCamera.transform.position = new Vector3(bounds.center.x, bounds.center.y, Camera.main.transform.position.z);
            playfieldCaptureCamera.orthographicSize = bounds.size.y * 0.5f;
            playfieldCaptureCamera.targetTexture = playfieldRenderTexture;
            if (v4BattleUi != null) v4BattleUi.SetBoardRenderTexture(playfieldRenderTexture);
            else battleUiV2?.SetBoardRenderTexture(playfieldRenderTexture);
        }

        private void EnsurePlayfieldCaptureCamera(Camera mainCamera)
        {
            if (playfieldCaptureCamera != null) return;

            GameObject captureObject = new GameObject("BattleUIV2_PlayfieldCaptureCamera");
            playfieldCaptureCamera = captureObject.AddComponent<Camera>();
            playfieldCaptureCamera.CopyFrom(mainCamera);
            playfieldCaptureCamera.depth = mainCamera.depth - 1f;
            playfieldCaptureCamera.rect = new Rect(0f, 0f, 1f, 1f);
            playfieldCaptureCamera.orthographic = true;
            if (useV4FullscreenGameplay)
            {
                playfieldCaptureCamera.clearFlags = CameraClearFlags.SolidColor;
                playfieldCaptureCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
        }

        private void EnsurePlayfieldRenderTexture()
        {
            if (playfieldRenderTexture != null) return;
            // Match V4's 711 × 1076 display element to avoid squeezing the camera image.
            int renderWidth = useV4FullscreenGameplay ? 1422 : 1340;
            int renderHeight = useV4FullscreenGameplay ? 2152 : 1320;
            playfieldRenderTexture = new RenderTexture(renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "BattleUIV2_Playfield",
                filterMode = FilterMode.Bilinear
            };
            playfieldRenderTexture.Create();
        }
    }
}
