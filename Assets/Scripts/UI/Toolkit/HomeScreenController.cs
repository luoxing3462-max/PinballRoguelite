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
        private Func<bool> startRun;
        private V4CardCollection wallet;
        private Label levelTitle;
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

        public void Setup(PanelSettings panel, V4CardCollection collection,
            Func<bool> start, Action shop, Action skills)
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
            levelTitle = root.Q<Label>("Home_Text_ChapterTitle");
            foreach (string name in new[] { "Home_Button_ChapterPrevious", "Home_Button_ChapterNext" })
            {
                var arrow = root.Q<Button>(name);
                arrow.focusable = false;
                arrow.pickingMode = PickingMode.Ignore;
                arrow.SetEnabled(false);
            }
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
            RefreshLevel();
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
            RefreshLevel();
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
            foreach (var child in artboard.Children())
                if (!child.ClassListContains("home-legacy-chapter")) child.SetEnabled(true);
            RefreshLevel();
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
            RefreshLevel();
            settingsButton.tooltip = GameText.Tr("设置");
            var storeButton = artboard.Q<Button>("Home_Button_MonetizationStore");
            storeButton.text = StoreScreenController.L("商城", "Store");
            storeButton.tooltip = storeButton.text;
            artboard.Q<Button>("Home_Button_PlayerAvatar").tooltip = GameText.Tr("玩家资料");
            artboard.Q<Button>("Home_Button_CardShop").tooltip = GameText.Tr("卡牌商店");
            artboard.Q<Button>("Home_Button_SkillUpgrade").tooltip = GameText.Tr("技能升级");
            settingsOverlay?.RefreshLanguage();
        }
        private void OpenSkillUpgrade() => Navigate(openSkills);

        private void OpenCardShop() => Navigate(openShop);
        private void StartAdventure()
        {
            if (navigating || ModalOpen || !isActiveAndEnabled) return;
            navigating = true;
            startButton.SetEnabled(false);
            if (startRun()) return;
            navigating = false;
            RefreshLevel();
            ShowNotice(GameText.IsEnglish ? "Could not save. Please retry." : "存档失败，请重试。");
        }

        private void RefreshLevel()
        {
            artboard.EnableInClassList("home-language-en", GameText.IsEnglish);
            levelTitle.text = $"LEVEL {wallet.HighestUnlockedLevel}";
            startButton.SetEnabled(!navigating && !ModalOpen);
            startButton.tooltip = GameText.Tr("开始游戏");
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
