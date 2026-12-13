using UnityEngine;

namespace PinballRoguelite
{
    public sealed class GameRoot : MonoBehaviour
    {
        private const string UiPrefabResourcePath = "Prefabs/UI";
        public RunState RunState { get; private set; } = new RunState();
        public V4CardCollection CardCollection { get; private set; }
        public Component CurrentScreen { get; private set; }
        private Canvas canvas;
        private GameSettings settings;
        private BattleProgression selectedChapter;
        private string chapterFeedback;
        private GameplayUiPrefabRegistry gameplayUiPrefabRegistry;
        private CoreSelectionUiPrefabRegistry coreSelectionUiPrefabRegistry;
        private StarTriggerRewardUiPrefabRegistry starTriggerRewardUiPrefabRegistry;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.orientation = ScreenOrientation.Portrait;
            Physics2D.gravity = new Vector2(0f, -10.8f);
            EnsureCamera();
            settings = GameSettings.Initialize(gameObject);
            CreateUi();
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            const string walletFile = "v4-card-collection-development.json";
#else
            const string walletFile = "v4-card-collection.json";
#endif
            CardCollection = new V4CardCollection(V4CardCatalog.Load(),
                System.IO.Path.Combine(Application.persistentDataPath, walletFile));
            ShowHome();
        }

        private void Start() => settings.StartAudio();

        private void OnApplicationFocus(bool focused)
        {
            if (focused) settings?.RefreshSystemLanguage();
            else settings?.Flush();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) settings?.Flush();
            else settings?.RefreshSystemLanguage();
        }

        private void OnApplicationQuit() => settings?.Flush();

        private void EnsureCamera()
        {
            var camera = Camera.main;
            if (camera == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                camera = go.AddComponent<Camera>();
            }
            if (FindAnyObjectByType<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();
            camera.orthographic = true;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.backgroundColor = GamePalette.Background;
            camera.clearFlags = CameraClearFlags.SolidColor;
            var fitter = camera.GetComponent<PortraitBoardCameraFitter>();
            if (fitter == null) fitter = camera.gameObject.AddComponent<PortraitBoardCameraFitter>();
            fitter.Apply();
        }

        private void CreateUi()
        {
            GameObject uiPrefab = Resources.Load<GameObject>(UiPrefabResourcePath);
            if (uiPrefab == null) throw new MissingReferenceException($"Missing Resources prefab: {UiPrefabResourcePath}");
            GameObject uiRoot = Instantiate(uiPrefab);
            uiRoot.name = "UI";
            canvas = uiRoot.GetComponentInChildren<Canvas>();
            if (canvas == null) throw new MissingComponentException("UI.prefab must contain a Canvas component.");
            gameplayUiPrefabRegistry = uiRoot.GetComponent<GameplayUiPrefabRegistry>();
            if (gameplayUiPrefabRegistry == null || gameplayUiPrefabRegistry.BattleUiPrefab == null || gameplayUiPrefabRegistry.BattleUiV2Prefab == null)
                throw new MissingReferenceException("UI.prefab must reference BattleUI.prefab and BattleUI_V2.prefab through GameplayUiPrefabRegistry.");
            coreSelectionUiPrefabRegistry = uiRoot.GetComponent<CoreSelectionUiPrefabRegistry>();
            if (coreSelectionUiPrefabRegistry == null || coreSelectionUiPrefabRegistry.CoreSelectionUiPrefab == null)
                throw new MissingReferenceException("UI.prefab must reference CoreSelectionUI.prefab through CoreSelectionUiPrefabRegistry.");
            starTriggerRewardUiPrefabRegistry = uiRoot.GetComponent<StarTriggerRewardUiPrefabRegistry>();
            if (starTriggerRewardUiPrefabRegistry == null || starTriggerRewardUiPrefabRegistry.StarTriggerRewardUiPrefab == null)
                throw new MissingReferenceException("UI.prefab must reference StarTriggerRewardUI.prefab through StarTriggerRewardUiPrefabRegistry.");
        }

        public void ShowHome()
        {
            RunState.EndRun();
            var home = ReplaceScreen<HomeScreenController>("CastleHome");
            home.Setup(gameplayUiPrefabRegistry.BattleUiV2Prefab.PanelSettings, CardCollection, selectedChapter,
                TryStartChapter, ShowCardShop, ShowSkillUpgrade, chapterFeedback);
            chapterFeedback = null;
        }

        private void ShowSkillUpgrade()
        {
            var screen = ReplaceScreen<V4SkillUpgradeScreen>("SkillUpgrade");
            screen.Setup(gameplayUiPrefabRegistry.BattleUiV2Prefab.PanelSettings, CardCollection, ShowHome);
        }

        public void ShowCardShop()
        {
            var shop = ReplaceScreen<V4CardShopScreen>("CardShop");
            shop.Setup(gameplayUiPrefabRegistry.BattleUiV2Prefab.PanelSettings, CardCollection, ShowHome);
        }

#if UNITY_EDITOR
        [ContextMenu("Debug/Start V4 Battle")]
        private void StartV4BattleInEditor()
        {
            if (Application.isPlaying && CurrentScreen is HomeScreenController)
                StartRun();
        }
#endif

        private bool TryStartChapter(BattleProgression chapter)
        {
            if (!(CurrentScreen is HomeScreenController) || chapter == null || !chapter.IsUnlocked(CardCollection))
                return false;
            selectedChapter = chapter;
            var checkpoint = CardCollection.RunCheckpoint;
            if (checkpoint?.territory == chapter.territoryId &&
                RunState.TryRestoreV4Checkpoint(checkpoint, CardCollection.Catalog))
            {
                ShowGameplay(RunState.ActiveLevel);
                return true;
            }
            return StartChapterRun(chapter);
        }

        private void StartRun() => StartChapterRun(BattleProgression.Load());

        private bool StartChapterRun(BattleProgression chapter)
        {
            if (!chapter.IsUnlocked(CardCollection) || !CardCollection.SetRunCheckpoint(null))
                return false;
            selectedChapter = chapter;
            RunState.StartNewRun(chapter);
            ShowGameplay(RunState.ActiveLevel);
            return true;
        }

        public void ShowGameplay(BattleLevel level)
        {
            if (level == null || RunState.ActiveLevel != level ||
                RunState.Progression?.IsUnlocked(CardCollection) != true) return;
            var screen = ReplaceScreen<GameplayScreen>("GameplayScreen");
            screen.Setup(level, gameplayUiPrefabRegistry.BattleUiPrefab, gameplayUiPrefabRegistry.BattleUiV2Prefab, starTriggerRewardUiPrefabRegistry.StarTriggerRewardUiPrefab,
                coreSelectionUiPrefabRegistry.CoreSelectionUiPrefab,
                RunState.Effects, RunState.Triggers, RunState.Behavior, RunState.Progression.levels.Length, RunState.EquippedMarbleIds, RunState, CardCollection);
            screen.LevelWon += AdvanceLevel;
            screen.VictoryTriggerRewardCompleted += AdvanceLevel;
            screen.RetryRequested += () => { if (CurrentScreen == screen) ShowGameplay(level); };
            screen.RestartRunRequested += () =>
            {
                if (CurrentScreen != screen) return;
                if (!CardCollection.SetRunCheckpoint(null))
                {
                    Debug.LogWarning("[V4] Could not abandon the run checkpoint.", this);
                    return;
                }
                chapterFeedback = screen.ChapterUnlockFeedback;
                ShowHome();
            };

            void AdvanceLevel()
            {
                if (CurrentScreen != screen || !RunState.CompleteLevel(level)) return;
                if (RunState.ActiveLevel != null) ShowGameplay(RunState.ActiveLevel);
                else ShowHome();
            }
        }

        private T ReplaceScreen<T>(string screenName) where T : Component
        {
            if (CurrentScreen != null)
            {
                CurrentScreen.gameObject.SetActive(false);
                Destroy(CurrentScreen.gameObject);
            }
            var rect = UiFactory.CreateRect(screenName, canvas.transform, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            var screen = rect.gameObject.AddComponent<T>();
            CurrentScreen = screen;
            return screen;
        }
    }
}
