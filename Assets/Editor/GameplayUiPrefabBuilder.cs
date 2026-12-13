using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace PinballRoguelite.Editor
{
    [InitializeOnLoad]
    public static class GameplayUiPrefabBuilder
    {
        private const string BattlePrefabPath = "Assets/Prefabs/UI/BattleUI.prefab";
        private const string UiRootPrefabPath = "Assets/Resources/Prefabs/UI.prefab";
        private const string FontAssetPath = "Assets/UI/Gameplay/Fonts/GameplayUIFont.asset";
        private const string FontSourcePath = "Assets/UI/Gameplay/Fonts/方正粗圆_GBK.ttf";
        private const string ProjectTmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        private const string TemporaryTmpSettingsPath = "Assets/Resources/TMP Settings.asset";

        static GameplayUiPrefabBuilder()
        {
            EditorApplication.delayCall += EnsureBattlePrefabExists;
        }

        [MenuItem("Pinball Roguelite/UI/Rebuild Battle UI Prefab (Overwrites Layout)")]
        public static void Rebuild()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");
            EnsureFolder("Assets/UI");
            EnsureFolder("Assets/UI/Gameplay");
            EnsureFolder("Assets/UI/Gameplay/Fonts");
            var art = BattleArtCatalogBuilder.EnsureCatalog();
            var font = LoadOrCreateFont();
            var root = CreateRect("BattleUI", null, Vector2.zero, Vector2.one);
            var view = root.gameObject.AddComponent<GameplayUiView>();
            var artTheme = root.gameObject.AddComponent<BattleArtTheme>();
            artTheme.Configure(art);
            var safeArea = CreateRect("SafeArea", root, Vector2.zero, Vector2.one);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            // The Figma artwork is kept in independent layers; only its decorative parts
            // live in Canvas. The board's colliders, pegs, slots and launcher stay world
            // objects, so no visual layer can accidentally change gameplay physics.
            var topBackdropMask = CreateRect("TopBackdropMask", safeArea, Vector2.zero, Vector2.one);
            SetPsdRect(topBackdropMask, 0f, 0f, 750f, 426f);
            topBackdropMask.gameObject.AddComponent<RectMask2D>();
            var topBackdrop = CreateImage("BattleBackgroundArt", topBackdropMask, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(topBackdrop, art.BattleBackground, false);
            SetPsdRect(topBackdrop.rectTransform, 0f, 0f, 750f, 510f);
            var groundBackdrop = CreateImage("BattleGroundArt", topBackdropMask, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(groundBackdrop, art.BattleGround, false);
            SetPsdRect(groundBackdrop.rectTransform, 0f, 165f, 750f, 250f);

            // The board's live physics is camera-rendered inside the 670 x 660 Figma viewport.
            // Render the lower backdrop only around that viewport so it decorates the board frame
            // without drawing over pegs, marbles, launcher visuals, or multiplier slots.  These
            // are deliberately solid bands: a masked full-size image can leak unrelated sprite
            // content into the board when Unity reuses a UI material after a screen transition.
            var bottomBackgroundSlices = CreateRect("BottomBackgroundSlices", safeArea, Vector2.zero, Vector2.one);
            var lowerBackdropColor = new Color(0.537f, 0.596f, 0.753f, 1f);
            CreateSolidBackgroundBand("BottomBackgroundTopBand", bottomBackgroundSlices, lowerBackdropColor, 0f, 402f, 750f, 51f);
            CreateSolidBackgroundBand("BottomBackgroundLeftBand", bottomBackgroundSlices, lowerBackdropColor, 0f, 453f, 40f, 660f);
            CreateSolidBackgroundBand("BottomBackgroundRightBand", bottomBackgroundSlices, lowerBackdropColor, 710f, 453f, 40f, 660f);
            CreateSolidBackgroundBand("BottomBackgroundBottomBand", bottomBackgroundSlices, lowerBackdropColor, 0f, 1113f, 750f, 221f);

            var playfield = CreateRect("PinballBoardArea", safeArea, Vector2.zero, Vector2.one);
            SetPsdRect(playfield, 13f, 426f, 724f, 714f);
            var physicsRoot = new GameObject("PlayfieldPhysicsRoot").transform;
            physicsRoot.SetParent(playfield, false);
            physicsRoot.gameObject.AddComponent<PlayfieldPhysicsHost>();

            var boardFrame = CreateImage("BoardFrameArt", playfield, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(boardFrame, art.BoardFrame, false);
            SetPsdRect(boardFrame.rectTransform, 0f, 0f, 724f, 714f);

            // BattleTopArea is the PSD's full 750 x 426 combat artboard. CombatDisplay reads
            // these authored RectTransforms and never resets their layout at runtime.
            var topHud = CreateRect("BattleTopArea", safeArea, Vector2.zero, Vector2.one);
            SetPsdRect(topHud, 0f, 0f, 750f, 426f);
            var battleInfo = CreateRect("BattleInfo", topHud, Vector2.zero, Vector2.one);
            SetPsdRect(battleInfo, 0f, 0f, 750f, 426f);
            var combat = battleInfo.gameObject.AddComponent<CombatDisplay>();
            var encounterTitle = CreateText("EncounterTitleText", battleInfo, font, "普通关 · 战斗区", 27,
                GamePalette.Blue, TextAlignmentOptions.Left, Vector2.zero, Vector2.one);
            SetPsdRect(encounterTitle.rectTransform, 0f, 0f, 1f, 1f);
            HideText(encounterTitle);
            var score = CreateText("ScoreText", battleInfo, font, "积分  0 / 140", 23, Color.white,
                TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            SetPsdRect(score.rectTransform, 0f, 0f, 1f, 1f);
            HideText(score);
            var remainingShots = CreateText("RemainingShotsText", battleInfo, font, "剩余发射  5 / 5", 21,
                GamePalette.Muted, TextAlignmentOptions.Right, Vector2.zero, Vector2.one);
            SetPsdRect(remainingShots.rectTransform, 0f, 0f, 1f, 1f);
            HideText(remainingShots);
            var previewBack = CreateImage("AttackPreviewBack", battleInfo, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(previewBack, art.DamageBack, true);
            SetPsdRect(previewBack.rectTransform, 265f, 368f, 220f, 53f);
            var damageTitle = CreateImage("DamageTitleArt", previewBack.rectTransform, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(damageTitle, art.DamageTitle, false);
            SetPsdRect(damageTitle.rectTransform, 12f, 5f, 70f, 42f);
            var attackPreview = CreateText("AttackPreviewText", previewBack.rectTransform, font, "0", 34,
                GamePalette.Pink, TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            SetPsdRect(attackPreview.rectTransform, 91f, 1f, 120f, 51f);
            var playerAvatar = CreateImage("PlayerAvatarPlaceholder", battleInfo, Color.clear, Vector2.zero, Vector2.one);
            SetPsdRect(playerAvatar.rectTransform, 52f, 196f, 133f, 127f);
            var playerName = CreateText("PlayerNameText", battleInfo, font, "弹珠勇者", 18,
                GamePalette.Hex("E2E8F0"), TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            SetPsdRect(playerName.rectTransform, 0f, 0f, 1f, 1f);
            HideText(playerName);
            var enemyAvatar = CreateImage("EnemyAvatarPlaceholder", battleInfo, Color.clear, Vector2.zero, Vector2.one);
            SetPsdRect(enemyAvatar.rectTransform, 510f, 147f, 203f, 170f);
            var enemyName = CreateText("EnemyNameText", battleInfo, font, "洞穴史莱姆", 17, Color.white,
                TextAlignmentOptions.Left, Vector2.zero, Vector2.one);
            SetPsdRect(enemyName.rectTransform, 519f, 346f, 120f, 22f);
            var enemyHealth = CreateText("EnemyHealthText", battleInfo, font, "100 / 100", 16,
                Color.white, TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            SetPsdRect(enemyHealth.rectTransform, 580f, 384f, 75f, 16f);
            var healthBack = CreateImage("EnemyHealthBar", battleInfo, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(healthBack, art.EnemyHealthBack, true);
            SetPsdRect(healthBack.rectTransform, 519f, 374f, 146f, 36f);
            var healthFill = CreateImage("EnemyHealthFill", healthBack.rectTransform, Color.white, Vector2.zero, Vector2.one);
            ApplySprite(healthFill, art.EnemyHealthFill, true);
            SetPsdRect(healthFill.rectTransform, 3f, 3f, 140f, 30f);
            healthFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            var progressLine = CreateRect("ProgressLine", battleInfo, Vector2.zero, Vector2.one);
            SetPsdRect(progressLine, 120f, 300f, 500f, 1f);
            progressLine.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
            var attackHint = CreateText("AttackHintText", battleInfo, font, "", 18, GamePalette.Muted,
                TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            SetPsdRect(attackHint.rectTransform, 0f, 0f, 1f, 1f);
            HideText(attackHint);

            var boardHint = CreateText("BoardHintText", safeArea, font, "", 27, Color.white, TextAlignmentOptions.Center,
                new Vector2(0.04f, 0.765f), new Vector2(0.96f, 0.81f));
            HideText(boardHint);
            var bottomHud = CreateRect("BottomControlArea", safeArea, Vector2.zero, Vector2.one);
            SetPsdRect(bottomHud, 0f, 1140f, 750f, 194f);
            var selectionPanel = CreateRect("MarbleSelectionPanel", bottomHud, Vector2.zero, Vector2.one);
            SetPsdRect(selectionPanel, 13f, 48f, 420f, 128f);
            var selectionTitle = CreateText("SelectionTitleText", selectionPanel, font, "", 26, Color.white,
                TextAlignmentOptions.Left, Vector2.zero, Vector2.one);
            SetPsdRect(selectionTitle.rectTransform, 0f, 0f, 1f, 1f);
            HideText(selectionTitle);
            var normal = CreateButton("NormalMarbleButton", selectionPanel, font, "普通弹珠", GamePalette.Blue, 30,
                Vector2.zero, Vector2.one, out var normalText);
            ApplySprite(normal.image, art.NormalButton, false);
            SetPsdRect(normal.image.rectTransform, 0f, 0f, 208f, 128f);
            var normalIcon = AddButtonIcon("NormalIconArt", normal.transform, art.NormalButtonIcon, Vector2.zero, Vector2.one);
            SetPsdRect(normalIcon.rectTransform, 79f, 18f, 48f, 48f);
            SetPsdRect(normalText.rectTransform, 44f, 75f, 119f, 27f);
            normalText.fontSize = 20f;
            var split = CreateButton("SplitMarbleButton", selectionPanel, font, "分裂弹珠 ×2", GamePalette.PanelLight, 30,
                Vector2.zero, Vector2.one, out var splitText);
            ApplySprite(split.image, art.SplitButton, false);
            SetPsdRect(split.image.rectTransform, 212f, 0f, 208f, 128f);
            var splitIcon = AddButtonIcon("SplitIconArt", split.transform, art.SplitButtonIcon, Vector2.zero, Vector2.one);
            SetPsdRect(splitIcon.rectTransform, 65f, 15f, 79f, 56f);
            SetPsdRect(splitText.rectTransform, 44f, 75f, 119f, 27f);
            splitText.fontSize = 20f;
            var launchPanel = CreateRect("LaunchPanel", bottomHud, Vector2.zero, Vector2.one);
            SetPsdRect(launchPanel, 442f, 29f, 297f, 147f);
            var chargeBack = CreateImage("ChargeBar", launchPanel, Color.clear, Vector2.zero, Vector2.one);
            SetPsdRect(chargeBack.rectTransform, 0f, 0f, 1f, 1f);
            var chargeFill = CreateImage("ChargeFill", chargeBack.rectTransform, Color.clear, Vector2.zero, Vector2.one);
            chargeFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            var chargeText = CreateText("ChargeValueText", chargeBack.rectTransform, font, "蓄力", 21, Color.white,
                TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            HideText(chargeText);
            var launch = CreateButton("LaunchButton", launchPanel, font, "按住蓄力\n松开发射", GamePalette.Green, 27,
                Vector2.zero, Vector2.one, out var launchText);
            ApplySprite(launch.image, art.LaunchButton, false);
            SetPsdRect(launch.image.rectTransform, 0f, 0f, 297f, 147f);
            var launchIcon = AddButtonIcon("LaunchIconArt", launch.transform, art.LaunchButtonIcon, Vector2.zero, Vector2.one);
            SetPsdRect(launchIcon.rectTransform, 34f, 32f, 59f, 59f);
            var launchDecoration = AddButtonIcon("LaunchDecorationArt", launch.transform, art.LaunchButtonDecoration,
                Vector2.zero, Vector2.one);
            SetPsdRect(launchDecoration.rectTransform, 109f, 29f, 154f, 87f);
            HideText(launchText);
            var hold = launch.gameObject.AddComponent<LaunchHoldButton>();

            var feedback = CreateRect("FloatingFeedbackLayer", safeArea, Vector2.zero, Vector2.one);
            var hitFeedback = CreateText("HitFeedbackText", feedback, font, "", 25, GamePalette.Cyan, TextAlignmentOptions.Center,
                new Vector2(0.25f, 0.68f), new Vector2(0.75f, 0.72f));
            var damageFeedback = CreateText("DamageFeedbackText", feedback, font, "", 31, GamePalette.Yellow,
                TextAlignmentOptions.Center, new Vector2(0.25f, 0.64f), new Vector2(0.75f, 0.68f));
            var settlementFeedback = CreateText("SettlementFeedbackText", feedback, font, "", 25, GamePalette.Green,
                TextAlignmentOptions.Center, new Vector2(0.25f, 0.60f), new Vector2(0.75f, 0.64f));

            var resultOverlay = CreateImage("ResultOverlay", safeArea, new Color(0.01f, 0.02f, 0.05f, 0.92f),
                Vector2.zero, Vector2.one).gameObject;
            var victoryPanel = CreateImage("VictoryPanel", resultOverlay.transform, GamePalette.PanelLight,
                new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.77f)).gameObject;
            var victoryTitle = CreateText("VictoryTitleText", victoryPanel.transform, font, "关卡通过", 62, GamePalette.Green,
                TextAlignmentOptions.Center, new Vector2(0.06f, 0.75f), new Vector2(0.94f, 0.94f));
            var victoryMessage = CreateText("VictoryMessageText", victoryPanel.transform, font, "", 32, Color.white,
                TextAlignmentOptions.Center, new Vector2(0.08f, 0.51f), new Vector2(0.92f, 0.75f));
            var victoryScore = CreateText("VictoryScoreText", victoryPanel.transform, font, "", 38, Color.white,
                TextAlignmentOptions.Center, new Vector2(0.08f, 0.39f), new Vector2(0.92f, 0.53f));
            var victoryButton = CreateButton("VictoryPrimaryButton", victoryPanel.transform, font, "返回地图", GamePalette.Blue, 36,
                new Vector2(0.17f, 0.12f), new Vector2(0.83f, 0.28f), out var victoryButtonText);
            var defeatPanel = CreateImage("DefeatPanel", resultOverlay.transform, GamePalette.PanelLight,
                new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.77f)).gameObject;
            var defeatTitle = CreateText("DefeatTitleText", defeatPanel.transform, font, "挑战失败", 62, GamePalette.Pink,
                TextAlignmentOptions.Center, new Vector2(0.06f, 0.75f), new Vector2(0.94f, 0.94f));
            var defeatMessage = CreateText("DefeatMessageText", defeatPanel.transform, font, "", 32, Color.white,
                TextAlignmentOptions.Center, new Vector2(0.08f, 0.51f), new Vector2(0.92f, 0.75f));
            var defeatScore = CreateText("DefeatScoreText", defeatPanel.transform, font, "", 38, Color.white,
                TextAlignmentOptions.Center, new Vector2(0.08f, 0.39f), new Vector2(0.92f, 0.53f));
            var retryButton = CreateButton("RetryButton", defeatPanel.transform, font, "重新挑战", GamePalette.Blue, 34,
                new Vector2(0.17f, 0.21f), new Vector2(0.83f, 0.35f), out var retryText);
            var restartButton = CreateButton("RestartButton", defeatPanel.transform, font, "重新开始冒险", GamePalette.Hex("475569"), 34,
                new Vector2(0.17f, 0.05f), new Vector2(0.83f, 0.18f), out var restartText);

            ApplyBindings(view, artTheme, combat, battleInfo, playerAvatar.rectTransform, playerName, attackPreview,
                enemyAvatar.rectTransform, enemyName, healthFill, enemyHealth, progressLine, encounterTitle,
                score, remainingShots, playfield, physicsRoot.GetComponent<PlayfieldPhysicsHost>(), boardHint, normal, split, launch, hold, chargeFill, chargeText, launchText,
                hitFeedback, damageFeedback, settlementFeedback, resultOverlay, victoryPanel, victoryTitle, victoryMessage,
                victoryScore, victoryButton, victoryButtonText, defeatPanel, defeatTitle, defeatMessage, defeatScore,
                retryButton, retryText, restartButton, restartText);
            resultOverlay.SetActive(false);
            victoryPanel.SetActive(true);
            defeatPanel.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, BattlePrefabPath);
            Object.DestroyImmediate(root.gameObject);
            RegisterPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("Pinball Roguelite/UI/Repair Battle Lower Backdrop")]
        public static void RepairLowerBackdrop()
        {
            var root = PrefabUtility.LoadPrefabContents(BattlePrefabPath);
            try
            {
                var safeArea = root.transform.Find("SafeArea");
                if (safeArea == null) throw new MissingReferenceException("BattleUI is missing its SafeArea container.");
                ReplaceLowerBackdrop(safeArea);
                PrefabUtility.SaveAsPrefabAsset(root, BattlePrefabPath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void EnsureBattlePrefabExists()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BattlePrefabPath) == null)
                Rebuild();
            else
            {
                RepairLowerBackdrop();
                RegisterPrefab();
            }
        }

        [MenuItem("Pinball Roguelite/UI/Import TMP Essential Resources")]
        public static void ImportTmpEssentials()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>(ProjectTmpSettingsPath) != null) return;
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>(TemporaryTmpSettingsPath) != null)
                AssetDatabase.DeleteAsset(TemporaryTmpSettingsPath);
            var package = UnityEditor.PackageManager.PackageInfo.FindForPackageName("com.unity.ugui");
            if (package == null) throw new System.InvalidOperationException("The UGUI package is unavailable.");
            var packagePath = Path.Combine(package.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
            AssetDatabase.ImportPackage(packagePath, false);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static TMP_FontAsset LoadOrCreateFont()
        {
            EnsureTmpSettings();
            var source = AssetDatabase.LoadAssetAtPath<Font>(FontSourcePath);
            if (source == null) throw new System.InvalidOperationException("The gameplay UI source font is missing.");
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (existing != null && AssetDatabase.GetAssetPath(existing.sourceFontFile) == FontSourcePath && AssetDatabase.LoadAllAssetsAtPath(FontAssetPath).Length >= 3) return existing;
            if (existing != null) AssetDatabase.DeleteAsset(FontAssetPath);
            var font = TMP_FontAsset.CreateFontAsset(source);
            font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            AssetDatabase.CreateAsset(font, FontAssetPath);
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            AssetDatabase.AddObjectToAsset(font.material, font);
            TMP_Settings.defaultFontAsset = font;
            EditorUtility.SetDirty(TMP_Settings.instance);
            AssetDatabase.SaveAssets();
            return font;
        }

        private static void EnsureTmpSettings()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>(ProjectTmpSettingsPath) == null)
                ImportTmpEssentials();
            TMP_Settings.LoadDefaultSettings();
            if (TMP_Settings.instance == null)
                throw new System.InvalidOperationException("Unable to initialize TMP Settings.");
        }

        private static void RegisterPrefab()
        {
            var uiRoot = PrefabUtility.LoadPrefabContents(UiRootPrefabPath);
            var scaler = uiRoot.GetComponentInChildren<CanvasScaler>(true);
            if (scaler == null) throw new System.InvalidOperationException("UI.prefab must contain a CanvasScaler.");
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(750f, 1334f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            var registry = uiRoot.GetComponent<GameplayUiPrefabRegistry>();
            if (registry == null) registry = uiRoot.AddComponent<GameplayUiPrefabRegistry>();
            var gameplayPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BattlePrefabPath).GetComponent<GameplayUiView>();
            var serialized = new SerializedObject(registry);
            serialized.FindProperty("_gameplayUiPrefab").objectReferenceValue = gameplayPrefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(uiRoot, UiRootPrefabPath);
            PrefabUtility.UnloadPrefabContents(uiRoot);
        }

        private static void ApplyBindings(GameplayUiView view, BattleArtTheme artTheme, CombatDisplay combat, RectTransform battleInfo,
            RectTransform playerAvatar, TMP_Text playerName, TMP_Text attackPreview, RectTransform enemyAvatar,
            TMP_Text enemyName, Image healthFill, TMP_Text enemyHealth, RectTransform progressLine, TMP_Text encounterTitle,
            TMP_Text score, TMP_Text remainingShots, RectTransform playfield, PlayfieldPhysicsHost physicsRoot,
            TMP_Text boardHint, Button normal, Button split, Button launch,
            LaunchHoldButton hold, Image chargeFill, TMP_Text chargeText, TMP_Text launchText, TMP_Text hitFeedback,
            TMP_Text damageFeedback, TMP_Text settlementFeedback, GameObject resultOverlay, GameObject victoryPanel,
            TMP_Text victoryTitle, TMP_Text victoryMessage, TMP_Text victoryScore, Button victoryButton,
            TMP_Text victoryButtonText, GameObject defeatPanel, TMP_Text defeatTitle, TMP_Text defeatMessage,
            TMP_Text defeatScore, Button retryButton, TMP_Text retryText, Button restartButton, TMP_Text restartText)
        {
            var serialized = new SerializedObject(view);
            SetReference(serialized, "_combatDisplay", combat);
            SetReference(serialized, "_artTheme", artTheme);
            SetReference(serialized, "_battleInfo", battleInfo);
            SetReference(serialized, "_playerAvatarPlaceholder", playerAvatar);
            SetReference(serialized, "_playerNameText", playerName);
            SetReference(serialized, "_attackPreviewText", attackPreview);
            SetReference(serialized, "_enemyAvatarPlaceholder", enemyAvatar);
            SetReference(serialized, "_enemyNameText", enemyName);
            SetReference(serialized, "_enemyHealthFill", healthFill);
            SetReference(serialized, "_enemyHealthText", enemyHealth);
            SetReference(serialized, "_progressLine", progressLine);
            SetReference(serialized, "_encounterTitleText", encounterTitle);
            SetReference(serialized, "_scoreText", score);
            SetReference(serialized, "_remainingShotsText", remainingShots);
            SetReference(serialized, "_playfield", playfield);
            SetReference(serialized, "_playfieldPhysicsRoot", physicsRoot);
            SetReference(serialized, "_boardHintText", boardHint);
            SetReference(serialized, "_normalMarbleButton", normal);
            SetReference(serialized, "_splitMarbleButton", split);
            SetReference(serialized, "_launchButton", launch);
            SetReference(serialized, "_launchHoldButton", hold);
            SetReference(serialized, "_chargeFill", chargeFill);
            SetReference(serialized, "_chargeValueText", chargeText);
            SetReference(serialized, "_launchButtonText", launchText);
            SetReference(serialized, "_hitFeedbackText", hitFeedback);
            SetReference(serialized, "_damageFeedbackText", damageFeedback);
            SetReference(serialized, "_settlementFeedbackText", settlementFeedback);
            SetReference(serialized, "_resultOverlay", resultOverlay);
            SetReference(serialized, "_victoryPanel", victoryPanel);
            SetReference(serialized, "_victoryTitleText", victoryTitle);
            SetReference(serialized, "_victoryMessageText", victoryMessage);
            SetReference(serialized, "_victoryScoreText", victoryScore);
            SetReference(serialized, "_victoryPrimaryButton", victoryButton);
            SetReference(serialized, "_victoryPrimaryText", victoryButtonText);
            SetReference(serialized, "_defeatPanel", defeatPanel);
            SetReference(serialized, "_defeatTitleText", defeatTitle);
            SetReference(serialized, "_defeatMessageText", defeatMessage);
            SetReference(serialized, "_defeatScoreText", defeatScore);
            SetReference(serialized, "_defeatRetryButton", retryButton);
            SetReference(serialized, "_defeatRetryText", retryText);
            SetReference(serialized, "_defeatRestartButton", restartButton);
            SetReference(serialized, "_defeatRestartText", restartText);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReference(SerializedObject serialized, string propertyName, Object value)
        {
            serialized.FindProperty(propertyName).objectReferenceValue = value;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            var name = System.IO.Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Image CreateImage(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            var image = CreateRect(name, parent, anchorMin, anchorMax).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void SetPsdRect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = Vector2.up;
            rect.anchorMax = Vector2.up;
            rect.pivot = Vector2.up;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, -y);
        }

        private static void ReplaceLowerBackdrop(Transform safeArea)
        {
            var existing = safeArea.Find("BottomBackgroundSlices");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var backdropBands = CreateRect("BottomBackgroundSlices", safeArea, Vector2.zero, Vector2.one);
            var lowerBackdropColor = new Color(0.537f, 0.596f, 0.753f, 1f);
            CreateSolidBackgroundBand("BottomBackgroundTopBand", backdropBands, lowerBackdropColor, 0f, 402f, 750f, 51f);
            CreateSolidBackgroundBand("BottomBackgroundLeftBand", backdropBands, lowerBackdropColor, 0f, 453f, 40f, 660f);
            CreateSolidBackgroundBand("BottomBackgroundRightBand", backdropBands, lowerBackdropColor, 710f, 453f, 40f, 660f);
            CreateSolidBackgroundBand("BottomBackgroundBottomBand", backdropBands, lowerBackdropColor, 0f, 1113f, 750f, 221f);
        }

        private static void CreateSolidBackgroundBand(string name, Transform parent, Color color, float x, float y, float width, float height)
        {
            var image = CreateImage(name, parent, color, Vector2.zero, Vector2.one);
            SetPsdRect(image.rectTransform, x, y, width, height);
        }

        private static TMP_Text CreateText(string name, Transform parent, TMP_FontAsset font, string value, float fontSize,
            Color color, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax)
        {
            var text = CreateRect(name, parent, anchorMin, anchorMax).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.text = value;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static Button CreateButton(string name, Transform parent, TMP_FontAsset font, string label, Color color,
            float fontSize, Vector2 anchorMin, Vector2 anchorMax, out TMP_Text labelText)
        {
            var image = CreateImage(name, parent, color, anchorMin, anchorMax);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = Color.Lerp(color, Color.white, 0.18f);
            colors.pressedColor = Color.Lerp(color, Color.black, 0.18f);
            colors.disabledColor = new Color(0.20f, 0.24f, 0.31f, 0.8f);
            colors.colorMultiplier = 1f;
            button.colors = colors;
            labelText = CreateText("Label", image.transform, font, label, fontSize, Color.white,
                TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            labelText.rectTransform.offsetMin = new Vector2(8f, 5f);
            labelText.rectTransform.offsetMax = new Vector2(-8f, -5f);
            return button;
        }

        private static void ApplySprite(Image image, Sprite sprite, bool sliced)
        {
            if (image == null || sprite == null) return;
            image.sprite = sprite;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = !sliced;
            image.color = Color.white;
        }

        private static void HideText(TMP_Text text)
        {
            if (text != null) text.enabled = false;
        }

        private static void UseNativeButtonSize(Image image, Sprite sprite, Vector2 anchor)
        {
            if (image == null || sprite == null) return;
            var rect = image.rectTransform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            image.SetNativeSize();
        }

        private static Image AddButtonIcon(string name, Transform parent, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax)
        {
            if (sprite == null) return null;
            var icon = CreateImage(name, parent, Color.white, anchorMin, anchorMax);
            ApplySprite(icon, sprite, false);
            return icon;
        }

        private static void LayoutButtonLabel(TMP_Text label, Vector2 anchorMin, Vector2 anchorMax, float fontSize)
        {
            label.rectTransform.anchorMin = anchorMin;
            label.rectTransform.anchorMax = anchorMax;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.fontSize = fontSize;
        }
    }
}
