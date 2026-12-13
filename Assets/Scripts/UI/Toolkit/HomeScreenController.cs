using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    public sealed class HomeScreenController : MonoBehaviour
    {
        private const string ResourcePath = "UI/Toolkit/Home/HomeScreen";
        private VisualElement viewport;
        private VisualElement safeArea;
        private VisualElement artboard;
        private BearPatternElement backgroundPattern;
        private Label username;
        private Label gold;
        private Label notice;
        private Button startButton;
        private Func<BattleProgression, bool> startRun;
        private V4CardCollection wallet;
        private int chapterIndex;
        private Button previousChapter, nextChapter;
        private Label chapterTitle, chapterName, chapterStatus;
        private VisualElement banner;
        private readonly VisualElement[] monsterPreviews = new VisualElement[3];
        private Action openShop;
        private Action openSkills;
        private IVisualElementScheduledItem hideNotice;
        private Rect lastSafeArea;
        private Vector2 lastScreenSize;
        private bool navigating;
        private GameSettings settings;
        private GameSettingsOverlay settingsOverlay;
        private VisualElement settingsHost;
        private Button settingsButton, profileButton;
        private VisualElement profileHost, storeHost;
        private bool ModalOpen => settingsHost != null || profileHost != null || storeHost != null;

        public void Setup(PanelSettings panel, V4CardCollection collection, BattleProgression selected,
            Func<BattleProgression, bool> start, Action shop, Action skills, string feedback = null)
        {
            wallet = collection;
            settings = GameSettings.Current;
            startRun = start;
            openShop = shop;
            openSkills = skills;
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>(ResourcePath);
            var root = document.rootVisualElement;
            viewport = root.Q("HomeViewport");
            backgroundPattern = root.Q<BearPatternElement>("Home_Background_BearPattern");
            safeArea = root.Q("HomeSafeArea");
            artboard = root.Q("HomeArtboard");
            username = root.Q<Label>("Home_Text_Username");
            gold = root.Q<Label>("HomeGold");
            notice = root.Q<Label>("HomeNotice");
            startButton = root.Q<Button>("Home_Button_Start");

            SetGold(wallet.Gold);
            var chapters = BattleProgression.Chapters;
            for (int i = 0; i < chapters.Count; i++)
                if (chapters[i] == selected) chapterIndex = i;

            previousChapter = root.Q<Button>("Home_Button_ChapterPrevious");
            nextChapter = root.Q<Button>("Home_Button_ChapterNext");
            chapterTitle = root.Q<Label>("Home_Text_ChapterTitle");
            chapterName = root.Q<Label>("HomeChapterName");
            chapterStatus = root.Q<Label>("HomeChapterStatus");
            banner = root.Q("Home_HeroCastleBanner");
            for (int i = 0; i < monsterPreviews.Length; i++)
                monsterPreviews[i] = root.Q($"Home_ChapterMonsterPreview_Enemy{i + 1:00}");
            previousChapter.clicked += () => SwitchChapter(-1);
            nextChapter.clicked += () => SwitchChapter(1);
            UpdateChapter();
            if (!string.IsNullOrEmpty(feedback)) ShowNotice(feedback);
            profileButton = root.Q<Button>("Home_Button_PlayerAvatar");
            profileButton.clicked += OpenPlayerProfile;
            settingsButton = root.Q<Button>("Home_Button_Settings");
            settingsButton.clicked += OpenSettings;
            settings.LanguageChanged += RefreshLanguage;
            RefreshLanguage();
            root.Q<Button>("Home_Button_SkillUpgrade").clicked += OpenSkillUpgrade;
            root.Q<Button>("Home_Button_CardShop").clicked += OpenCardShop;
            var storeButton = root.Q<Button>("Home_Button_MonetizationStore");
            storeButton.style.display = StoreCatalog.Shared.homeEntryEnabled ? DisplayStyle.Flex : DisplayStyle.None;
            storeButton.clicked += OpenMonetizationStore;
            startButton.clicked += StartAdventure;

            viewport.RegisterCallback<GeometryChangedEvent>(_ => ApplySafeArea());
            safeArea.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float scale = Mathf.Min(evt.newRect.width / 750f, evt.newRect.height / 1334f);
                if (scale > 0f) artboard.style.scale = new Scale(new Vector3(scale, scale, 1f));
            });
            viewport.schedule.Execute(CheckSafeArea).Every(250);
        }

        private void RefreshProfile()
        {
            var profile = wallet.Profile;
            var catalog = ProfileCatalog.Instance;
            username.text = PlayerProfileScreen.DisplayName(profile);
            PlayerProfileScreen.DrawAppearance(profileButton, profileButton.Q("Home_Image_PlayerAvatar"),
                profileButton.Q("Home_Image_PlayerAvatarFrame"), catalog.FindAvatar(profile.SelectedAvatarId),
                catalog.FindFrame(profile.SelectedAvatarFrameId), 4f);
            if (profile.SelectedAvatarId == catalog.defaultAvatarId) profileButton.style.backgroundColor = Color.clear;
        }

        public void SetGold(int balance) => gold.text = GameText.Format("金币  {0}", balance);

        private void OpenPlayerProfile()
        {
            if (navigating || ModalOpen) return;
            if (!wallet.EnsurePlayerProfile())
            {
                ShowNotice(GameText.IsEnglish ? "Could not save profile. Try again." : "无法保存档案，请重试。");
                return;
            }
            backgroundPattern.SetPaused(true);
            artboard.SetEnabled(false);
            artboard.style.visibility = Visibility.Hidden;
            profileHost = new VisualElement { name = "HomeProfileHost" };
            profileHost.style.position = Position.Absolute;
            profileHost.StretchToParentSize();
            safeArea.Add(profileHost);
            _ = new PlayerProfileScreen(profileHost, wallet, CloseProfile, RefreshProfile);
        }

        private void CloseProfile()
        {
            profileHost.RemoveFromHierarchy();
            profileHost = null;
            backgroundPattern.SetPaused(false);
            artboard.style.visibility = Visibility.Visible;
            artboard.SetEnabled(true);
            UpdateChapter();
            RefreshProfile();
            profileButton.Focus();
        }

        private void OpenMonetizationStore()
        {
            if (navigating || ModalOpen || !StoreCatalog.Shared.homeEntryEnabled) return;
            backgroundPattern.SetPaused(true);
            artboard.SetEnabled(false);
            artboard.style.visibility = Visibility.Hidden;
            storeHost = new VisualElement { name = "HomeStoreHost" };
            storeHost.style.position = Position.Absolute;
            storeHost.StretchToParentSize();
            safeArea.Add(storeHost);
            _ = new StoreScreenController(storeHost, wallet, CloseMonetizationStore);
        }

        private void CloseMonetizationStore()
        {
            if (wallet.Store.WatchingAd) return;
            storeHost.RemoveFromHierarchy();
            storeHost = null;
            backgroundPattern.SetPaused(false);
            artboard.style.visibility = Visibility.Visible;
            artboard.SetEnabled(true);
            SetGold(wallet.Gold);
            UpdateChapter();
            artboard.Q<Button>("Home_Button_MonetizationStore").Focus();
        }

        private void OpenSettings()
        {
            if (navigating || ModalOpen) return;
            backgroundPattern.SetPaused(true);
            foreach (var child in artboard.Children()) child.SetEnabled(false);
            settingsHost = new VisualElement { name = "HomeSettingsHost" };
            settingsHost.style.position = Position.Absolute;
            settingsHost.StretchToParentSize();
            artboard.Add(settingsHost);
            settingsOverlay = new GameSettingsOverlay(settingsHost, settings, CloseSettings, wallet.Store, () => SetGold(wallet.Gold));
        }

        private void CloseSettings()
        {
            settingsHost.RemoveFromHierarchy();
            settingsHost = null;
            settingsOverlay = null;
            backgroundPattern.SetPaused(false);
            foreach (var child in artboard.Children()) child.SetEnabled(true);
            UpdateChapter();
            settings.Flush();
            settingsButton.Focus();
        }

        private void OnDestroy()
        {
            if (settings != null) settings.LanguageChanged -= RefreshLanguage;
        }

        private void RefreshLanguage()
        {
            SetGold(wallet.Gold);
            RefreshProfile();
            UpdateChapter();
            settingsButton.tooltip = GameText.Tr("设置");
            var storeButton = artboard.Q<Button>("Home_Button_MonetizationStore");
            storeButton.text = StoreScreenController.L("商城", "Store");
            storeButton.tooltip = storeButton.text;
            artboard.Q<Button>("Home_Button_PlayerAvatar").tooltip = GameText.Tr("玩家资料");
            artboard.Q<Button>("Home_Button_CardShop").tooltip = GameText.Tr("卡牌商店");
            artboard.Q<Button>("Home_Button_SkillUpgrade").tooltip = GameText.Tr("技能升级");
            previousChapter.tooltip = GameText.Tr("上一章");
            nextChapter.tooltip = GameText.Tr("下一章");
            settingsOverlay?.RefreshLanguage();
        }
        private void OpenSkillUpgrade() => Navigate(openSkills);

        private void OpenCardShop() => Navigate(openShop);
        private void StartAdventure()
        {
            if (navigating || ModalOpen || !isActiveAndEnabled) return;
            var chapter = BattleProgression.Chapters[chapterIndex];
            if (!chapter.IsUnlocked(wallet)) return;
            navigating = true;
            startButton.SetEnabled(false);
            if (startRun(chapter)) return;
            navigating = false;
            UpdateChapter();
        }

        private void SwitchChapter(int direction)
        {
            int next = chapterIndex + direction;
            if (navigating || ModalOpen || !isActiveAndEnabled || next < 0 || next >= BattleProgression.Chapters.Count) return;
            chapterIndex = next;
            UpdateChapter();
        }

        private void UpdateChapter()
        {
            var chapters = BattleProgression.Chapters;
            var chapter = chapters[chapterIndex];
            bool unlocked = chapter.IsUnlocked(wallet);
            bool cleared = wallet.HasClearedTerritory(chapter.territoryId);
            artboard.EnableInClassList("home-language-en", GameText.IsEnglish);
            chapterTitle.text = GameText.Tr(chapter.displayNumber);
            chapterName.text = GameText.Tr(chapter.chapterName);
            chapterStatus.text = !unlocked ? chapter.UnlockCondition : cleared
                ? (chapterIndex == chapters.Count - 1 && wallet.IsEndlessUnlocked
                    ? GameText.Tr("已通关 · 无尽模式已解锁") : GameText.Tr("已通关 · 可再次挑战"))
                : GameText.Tr("已解锁");
            var backdrop = Resources.Load<Texture2D>(chapter.previewImage);
            if (backdrop != null) banner.style.backgroundImage = new StyleBackground(backdrop);
            banner.style.unityBackgroundImageTintColor = ColorUtility.TryParseHtmlString(chapter.previewTint, out Color tint)
                ? tint : Color.white;
            for (int i = 0; i < monsterPreviews.Length; i++)
            {
                string path = i < chapter.previewMonsterIcons.Length ? chapter.previewMonsterIcons[i] : null;
                Texture2D texture = string.IsNullOrEmpty(path) ? null : Resources.Load<Texture2D>(path);
                monsterPreviews[i].style.backgroundImage = texture != null ? new StyleBackground(texture)
                    : new StyleBackground(StyleKeyword.None);
                monsterPreviews[i].tooltip = chapter.previewMonsterIds != null && i < chapter.previewMonsterIds.Length
                    ? BattleProgression.Monster(chapter.previewMonsterIds[i]).LocalizedName : null;
            }

            SetArrowVisible(previousChapter, chapterIndex > 0);
            SetArrowVisible(nextChapter, chapterIndex < chapters.Count - 1);
            startButton.SetEnabled(unlocked && !ModalOpen);
            previousChapter.SetEnabled(chapterIndex > 0 && !ModalOpen);
            nextChapter.SetEnabled(chapterIndex < chapters.Count - 1 && !ModalOpen);
            startButton.tooltip = unlocked ? GameText.Tr("开始游戏") : chapter.UnlockCondition;
        }

        private static void SetArrowVisible(Button button, bool visible)
        {
            if (!visible) button.Blur();
            button.focusable = visible;
            button.SetEnabled(visible);
            button.pickingMode = visible ? PickingMode.Position : PickingMode.Ignore;
            button.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Navigate(Action destination)
        {
            if (navigating || ModalOpen || !isActiveAndEnabled || destination == null) return;
            navigating = true;
            startButton.SetEnabled(false);
            destination.Invoke();
        }

        private void ShowNotice(string message)
        {
            notice.text = message;
            notice.style.display = DisplayStyle.Flex;
            hideNotice?.Pause();
            hideNotice = notice.schedule.Execute(() => notice.style.display = DisplayStyle.None).StartingIn(1800);
        }

        private void CheckSafeArea()
        {
            if (Screen.safeArea != lastSafeArea || lastScreenSize.x != Screen.width || lastScreenSize.y != Screen.height)
                ApplySafeArea();
        }

        private void ApplySafeArea()
        {
            float width = viewport.layout.width;
            float height = viewport.layout.height;
            if (!(width > 0f && height > 0f) || Screen.width <= 0 || Screen.height <= 0) return;

            lastSafeArea = Screen.safeArea;
            lastScreenSize = new Vector2(Screen.width, Screen.height);
            safeArea.style.left = width * (lastSafeArea.xMin / Screen.width);
            safeArea.style.right = width * (1f - lastSafeArea.xMax / Screen.width);
            safeArea.style.top = height * (1f - lastSafeArea.yMax / Screen.height);
            safeArea.style.bottom = height * (lastSafeArea.yMin / Screen.height);
        }
    }
}
