using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    /// <summary>
    /// V4 Toolkit host. It binds independent PSD layer exports to named UXML elements and keeps
    /// physics, counters and input editable rather than rendering a full PSD composite.
    /// </summary>
    public sealed class V4BattleUIController : MonoBehaviour
    {
        private UIDocument document;
        private VisualElement root;
        private VisualElement boardRender;
        private BattleCollisionDamageFeedback monsterDamageFeedback;
        private VisualElement cardButton;
        private Button launchButton, rapidButton;
        private int rapidPointer = -1;
        internal bool RapidHeld => rapidPointer >= 0;
        internal float RapidPressedAt { get; private set; }
        private Label goldText;
        private VisualElement ammoStack;
        private VisualElement ammoSlotArt;
        private Label cardChargeText;
        private VisualElement cardOverlay;
        private readonly Button[] rewardButtons = new Button[4];
        private bool cardReady;
        private bool inputLocked;
        private Button pauseButton, restartButton, resumeButton, exitButton;
        private VisualElement pauseOverlay, pausePanel;
        private Label pauseError;
        private Rect lastSafeArea;
        private Vector2 lastViewport;
        private Vector2Int lastScreen;
        private bool requireNewPress;

        internal event Action PauseRequested;
        internal event Action ResumeRequested;
        internal event Action RestartLevelRequested;
        internal event Action ExitLevelRequested;

        public event Action ChargeStarted;
        public event Action ChargeReleased;
        public event Action CardRequested;
        public event Action<V4ShopCard> CardSelected;

        public static V4BattleUIController Create(BattleUIV2Controller legacy, Transform parent)
        {
            if (legacy == null || legacy.PanelSettings == null)
                throw new MissingReferenceException("BattleUI V4 requires the registered BattleUI V2 panel settings.");
            GameObject host = new GameObject("BattleUI_V4");
            host.transform.SetParent(parent, false);
            UIDocument uiDocument = host.AddComponent<UIDocument>();
            uiDocument.panelSettings = legacy.PanelSettings;
            uiDocument.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/Toolkit/BattleV4/BattleScreenV4");
            if (uiDocument.visualTreeAsset == null)
                throw new MissingReferenceException("BattleScreenV4.uxml must be under Assets/Resources/UI/Toolkit/BattleV4.");
            V4BattleUIController controller = host.AddComponent<V4BattleUIController>();
            controller.document = uiDocument;
            controller.Bind();
            legacy.SetScreenVisible(false);
            return controller;
        }

        // code-gate: semantic-boundary=ui-toolkit-lifecycle-bind
        // code-gate: semantic-boundary=ui-toolkit-lifecycle-bind
        private void OnEnable() => Bind();

        private void OnDisable()
        {
            CancelRapidFire();
            if (rapidButton != null)
            {
                rapidButton.UnregisterCallback<PointerDownEvent>(OnRapidDown, TrickleDown.TrickleDown);
                rapidButton.UnregisterCallback<PointerUpEvent>(OnRapidUp, TrickleDown.TrickleDown);
                rapidButton.UnregisterCallback<PointerCancelEvent>(OnRapidCancel, TrickleDown.TrickleDown);
                rapidButton.UnregisterCallback<PointerCaptureOutEvent>(OnRapidCaptureLost);
            }
            SetLaunchCharge(false);
            monsterDamageFeedback?.Clear();
            if (launchButton != null)
            {
                launchButton.UnregisterCallback<PointerDownEvent>(OnLaunchPointerDown, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<PointerUpEvent>(OnLaunchPointerUp, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<PointerCancelEvent>(OnLaunchPointerCancel, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<MouseDownEvent>(OnLaunchMouseDown, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<MouseUpEvent>(OnLaunchMouseUp, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<NavigationSubmitEvent>(OnLaunchSubmit, TrickleDown.TrickleDown);
                launchButton.clicked -= OnLaunchClicked;
            }
            if (cardButton != null) cardButton.UnregisterCallback<ClickEvent>(OnCardClicked);
            if (pauseButton != null)
            {
                pauseButton.clicked -= OnPause;
                restartButton.clicked -= OnRestart;
                resumeButton.clicked -= OnResume;
                exitButton.clicked -= OnExit;
            }
            root = null;
        }

        private void Bind()
        {
            if (document == null) document = GetComponent<UIDocument>();
            if (document == null || document.rootVisualElement == null || root != null) return;
            root = document.rootVisualElement.Q<VisualElement>("battle-screen-v4");
            boardRender = root?.Q<VisualElement>("v4-board-render");
            if (boardRender != null)
                monsterDamageFeedback = new BattleCollisionDamageFeedback(boardRender, null, compact: true);
            cardButton = root?.Q<VisualElement>("card-reward-button-card");
            launchButton = root?.Q<Button>("launch-button");
            if (root == null) return;
            document.rootVisualElement.style.backgroundColor = (Color)new Color32(63, 84, 104, 255);
            GameText.LocalizeTree(document.rootVisualElement);
            rapidButton = root.Q<Button>("rapid-fire-button");
            rapidButton.Q("rapid-fire-text").EnableInClassList("english", GameText.IsEnglish);
            rapidButton.RegisterCallback<PointerDownEvent>(OnRapidDown, TrickleDown.TrickleDown);
            rapidButton.RegisterCallback<PointerUpEvent>(OnRapidUp, TrickleDown.TrickleDown);
            rapidButton.RegisterCallback<PointerCancelEvent>(OnRapidCancel, TrickleDown.TrickleDown);
            rapidButton.RegisterCallback<PointerCaptureOutEvent>(OnRapidCaptureLost);
            pauseButton = root.Q<Button>("v4-pause");
            pauseOverlay = document.rootVisualElement.Q("v4-pause-overlay");
            pausePanel = pauseOverlay.Q("v4-pause-panel");
            restartButton = pausePanel.Q<Button>("v4-pause-restart");
            resumeButton = pausePanel.Q<Button>("v4-pause-resume");
            exitButton = pausePanel.Q<Button>("v4-pause-exit");
            pauseError = pausePanel.Q<Label>("v4-pause-error");
            pauseButton.clicked += OnPause;
            restartButton.clicked += OnRestart;
            resumeButton.clicked += OnResume;
            exitButton.clicked += OnExit;
            lastViewport = Vector2.zero;
            if (GameText.IsEnglish && launchButton != null)
            {
                launchButton.Q("launch-button-text").style.display = DisplayStyle.None;
                launchButton.Q("launch-button-text-english").style.display = DisplayStyle.Flex;
            }
            goldText = root?.Q<Label>("gold-counter-text");
            ammoSlotArt = root?.Q<VisualElement>("ammo-reserve-slot-background");
            ammoStack = root?.Q("ammo-reserve-stack");
            cardChargeText = root?.Q<Label>("card-charge-text");
            cardOverlay = root?.Q<VisualElement>("card-reward-overlay");
            for (int index = 0; index < rewardButtons.Length; index++)
            {
                Button button = root?.Q<Button>($"v4-card-choice-{index}");
                rewardButtons[index] = button;
                if (button != null) button.clicked += () => SelectCard(button.userData as V4ShopCard);
            }
            if (launchButton != null)
            {
                // Button's built-in Clickable can consume PointerDown during its normal target
                // handling. Capture the full press lifecycle before that happens so short-click
                // and hold-release always reach the shared launch flow.
                launchButton.RegisterCallback<PointerDownEvent>(OnLaunchPointerDown, TrickleDown.TrickleDown);
                launchButton.RegisterCallback<PointerUpEvent>(OnLaunchPointerUp, TrickleDown.TrickleDown);
                launchButton.RegisterCallback<PointerCancelEvent>(OnLaunchPointerCancel, TrickleDown.TrickleDown);
                launchButton.RegisterCallback<MouseDownEvent>(OnLaunchMouseDown, TrickleDown.TrickleDown);
                launchButton.RegisterCallback<MouseUpEvent>(OnLaunchMouseUp, TrickleDown.TrickleDown);
                launchButton.RegisterCallback<NavigationSubmitEvent>(OnLaunchSubmit, TrickleDown.TrickleDown);
                launchButton.clicked += OnLaunchClicked;
            }
            if (cardButton != null) cardButton.RegisterCallback<ClickEvent>(OnCardClicked);
        }

        private void OnPause() => PauseRequested?.Invoke();
        private void OnRestart() => RestartLevelRequested?.Invoke();
        private void OnResume() => ResumeRequested?.Invoke();
        private void OnExit() => ExitLevelRequested?.Invoke();

        private void LateUpdate()
        {
            if (root == null) return;
            Vector2 size = document.rootVisualElement.contentRect.size;
            Rect safe = Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (!(size.x > 0 && size.y > 0) || screen.x <= 0 || screen.y <= 0 ||
                (lastViewport == size && lastSafeArea == safe && lastScreen == screen)) return;
            lastViewport = size;
            lastSafeArea = safe;
            lastScreen = screen;
            if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, screen.x, screen.y);
            float left = size.x * safe.xMin / screen.x;
            float top = size.y * (1 - safe.yMax / screen.y);
            float right = size.x * (1 - safe.xMax / screen.x);
            float bottom = size.y * safe.yMin / screen.y;
            float width = size.x - left - right, height = size.y - top - bottom;
            // Fit the original artwork as one unit, including the launcher and its hit area.
            float fit = Mathf.Min(width / 750f, height / 1334f);
            root.style.scale = new Scale(new Vector3(fit, fit, 1));
            root.style.left = left + (width - 750f * fit) * .5f;
            root.style.top = top + (height - 1334f * fit) * .5f;
            pauseOverlay.style.paddingLeft = left;
            pauseOverlay.style.paddingRight = right;
            pauseOverlay.style.paddingTop = top;
            pauseOverlay.style.paddingBottom = bottom;
            float scale = Mathf.Min(1f, Mathf.Min(width / 556f, height / 604f));
            pausePanel.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        internal void SetPauseAvailable(bool available)
        {
            if (pauseButton == null) return;
            pauseButton.SetEnabled(available);
            pauseButton.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
        }

        internal void SetPauseVisible(bool visible)
        {
            if (visible) requireNewPress = true;
            pauseError.style.display = DisplayStyle.None;
            pauseOverlay.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible) resumeButton.Focus();
        }

        internal void ShowPauseSaveError()
        {
            pauseError.text = GameText.Tr("保存失败，请重试。");
            pauseError.style.display = DisplayStyle.Flex;
        }

        internal OpeningFourChoiceController ShowOpeningChoice(float opacity, Func<V4PegKind, bool> choose)
        {
            return new OpeningFourChoiceController(document.rootVisualElement, opacity, choose);
        }

        public void SetBoardRenderTexture(RenderTexture texture)
        {
            if (boardRender == null || texture == null) return;
            boardRender.style.backgroundImage = new StyleBackground(new Background { renderTexture = texture });
        }

        public void ShowMonsterDamage(float amount, Vector2 viewport)
        {
            if (boardRender == null || float.IsNaN(boardRender.contentRect.width) || float.IsNaN(boardRender.contentRect.height) ||
                boardRender.contentRect.width <= 0f || boardRender.contentRect.height <= 0f) return;
            Vector2 anchor = new Vector2(viewport.x * boardRender.contentRect.width,
                (1f - viewport.y) * boardRender.contentRect.height - 27f);
            monsterDamageFeedback?.ShowText(amount.ToString("0.##"), anchor, Color.white);
        }

        public float SetLaunchCharge(bool charging, float percent = 0f)
        {
            root?.EnableInClassList("is-launch-charging", charging);
            if (ammoSlotArt == null) return 0f;
            const float maximumCompression = .68f;
            float compression = charging ? maximumCompression * Mathf.Clamp01(percent / 100f) : 0f;
            ammoSlotArt.style.scale = new Scale(new Vector3(1f, 1f - compression, 1f));
            return ammoSlotArt.layout.height > 0f ? ammoSlotArt.layout.height * compression : 0f;
        }

        public void SetAmmo(int current, bool launcherHasMarble)
        {
            int reserve = Mathf.Max(0, current - (launcherHasMarble ? 1 : 0));
            if (ammoStack != null)
            {
                for (int i = 0; i < ammoStack.childCount; i++)
                    ammoStack[i].style.display = i < reserve ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (launchButton != null) launchButton.SetEnabled(!inputLocked && current > 0);
        }

        public void SetGold(int current)
        {
            if (goldText != null) goldText.text = current.ToString();
        }

        public void SetCardCharge(float current, int required, float inactiveOpacity)
        {
            bool ready = required > 0 && current >= required;
            cardReady = ready;
            if (cardChargeText != null)
                cardChargeText.text = current.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + $"/{required}";
            if (cardButton != null)
            {
                cardButton.style.opacity = ready ? 1f : inactiveOpacity + (1f - inactiveOpacity) * Mathf.Clamp01(current / Mathf.Max(1, required));
                cardButton.EnableInClassList("is-card-ready", ready);
            }
        }

        public void SetInputLocked(bool locked, int availableAmmo)
        {
            inputLocked = locked;
            if (launchButton != null) launchButton.SetEnabled(!locked && availableAmmo > 0);
        }

        /// <summary>
        /// Uses the mounted UI Toolkit panel's actual button bounds.  GameplayScreen calls this
        /// only as a mouse/touch fallback when the current Editor input module does not dispatch
        /// a Toolkit pointer event; it still invokes the same ChargeStarted/ChargeReleased flow.
        /// </summary>
        public bool IsPointerOverLaunchButton(Vector2 screenPosition)
        {
            if (launchButton == null || launchButton.panel == null || !launchButton.enabledInHierarchy)
                return false;
            screenPosition.y = Screen.height - screenPosition.y;
            Vector2 panelPosition = RuntimePanelUtils.ScreenToPanel(launchButton.panel, screenPosition);
            return launchButton.worldBound.Contains(panelPosition);
        }

        public bool IsPointerOverCardButton(Vector2 screenPosition) =>
            cardReady && ContainsScreenPosition(cardButton, screenPosition);

        public void TrySelectRewardAtScreenPosition(Vector2 screenPosition)
        {
            foreach (Button button in rewardButtons)
            {
                if (button == null || button.userData is not V4ShopCard card ||
                    button.resolvedStyle.display == DisplayStyle.None || !ContainsScreenPosition(button, screenPosition))
                    continue;
                SelectCard(card);
                return;
            }
        }

        private static bool ContainsScreenPosition(VisualElement element, Vector2 screenPosition)
        {
            if (element?.panel == null || !element.enabledInHierarchy) return false;
            screenPosition.y = Screen.height - screenPosition.y;
            return element.worldBound.Contains(RuntimePanelUtils.ScreenToPanel(element.panel, screenPosition));
        }

        public void ShowCards(V4ShopCard[] cards)
        {
            if (cards == null || cards.Length == 0 || cards.Length > rewardButtons.Length || cardOverlay == null) return;
            inputLocked = true;
            for (int index = 0; index < rewardButtons.Length; index++)
            {
                Button button = rewardButtons[index];
                if (button == null) continue;
                bool hasOffer = index < cards.Length;
                button.style.display = hasOffer ? DisplayStyle.Flex : DisplayStyle.None;
                button.userData = hasOffer ? cards[index] : null;
                if (hasOffer) button.text = $"{GameText.Tr(cards[index].name)}\n{GameText.Tr(cards[index].description)}";
                button.SetEnabled(hasOffer);
            }
            cardOverlay.style.display = DisplayStyle.Flex;
        }

        public void HideCards()
        {
            if (cardOverlay != null) cardOverlay.style.display = DisplayStyle.None;
            foreach (Button button in rewardButtons)
                if (button != null) button.userData = null;
        }

        internal void SetRapidEnabled(bool enabled)
        {
            if (!enabled) CancelRapidFire();
            rapidButton.SetEnabled(enabled);
        }

        private void OnRapidDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || RapidHeld || !rapidButton.enabledInHierarchy) return;
            evt.StopImmediatePropagation();
            rapidPointer = evt.pointerId;
            RapidPressedAt = Time.time;
            requireNewPress = true;
            rapidButton.CapturePointer(rapidPointer);
            rapidButton.AddToClassList("is-held");
        }

        private void OnRapidUp(PointerUpEvent evt)
        {
            if (evt.pointerId == rapidPointer && evt.button == 0) CancelRapidFire();
        }

        private void OnRapidCancel(PointerCancelEvent evt)
        {
            if (evt.pointerId == rapidPointer) CancelRapidFire();
        }

        private void OnRapidCaptureLost(PointerCaptureOutEvent evt)
        {
            if (evt.pointerId == rapidPointer) CancelRapidFire();
        }

        internal void CancelRapidFire()
        {
            if (!RapidHeld) return;
            int pointer = rapidPointer;
            rapidPointer = -1;
            rapidButton.RemoveFromClassList("is-held");
            if (rapidButton.HasPointerCapture(pointer)) rapidButton.ReleasePointer(pointer);
        }

        private void OnLaunchPointerDown(PointerDownEvent _)
        {
            if (inputLocked) return;
            requireNewPress = false;
            Debug.Log("[V4Launch] UI PointerDown received.", this);
            ChargeStarted?.Invoke();
        }

        private void OnLaunchPointerUp(PointerUpEvent _)
        {
            Debug.Log("[V4Launch] UI PointerUp received.", this);
            ReleaseLaunchFromAnyPressPath();
        }

        private void OnLaunchPointerCancel(PointerCancelEvent _)
        {
            Debug.Log("[V4Launch] UI PointerCancel received.", this);
            ReleaseLaunchFromAnyPressPath();
        }

        private void OnLaunchMouseDown(MouseDownEvent _)
        {
            if (inputLocked) return;
            requireNewPress = false;
            Debug.Log("[V4Launch] UI MouseDown received.", this);
            ChargeStarted?.Invoke();
        }

        private void OnLaunchMouseUp(MouseUpEvent _)
        {
            Debug.Log("[V4Launch] UI MouseUp received.", this);
            ReleaseLaunchFromAnyPressPath();
        }

        private void ReleaseLaunchFromAnyPressPath()
        {
            // A second finger may have opened the menu while launch held a capture.
            if (inputLocked || requireNewPress) return;
            // Some Editor input routes currently forward only PointerUp to this retained-mode
            // button.  StartCharging is idempotent, so calling it here preserves a normal held
            // charge while also turning an up-only short click into a valid minimum-power launch.
            // GameplayScreen owns the authoritative turn, result, and ammo checks. This avoids a
            // stale UI-side lock permanently rejecting a valid player turn after initialization.
            ChargeStarted?.Invoke();
            ChargeReleased?.Invoke();
        }

        private void OnLaunchSubmit(NavigationSubmitEvent _) => requireNewPress = false;

        private void OnLaunchClicked()
        {
            if (inputLocked || requireNewPress) return;
            // This is the final short-press fallback for panels that emit ClickEvent but do not
            // forward a down event. StartCharging is idempotent, so it does not disturb a
            // genuine hold that already started through PointerDown or MouseDown.
            Debug.Log("[V4Launch] UI Click fallback received.", this);
            ChargeStarted?.Invoke();
            ChargeReleased?.Invoke();
        }
        private void OnCardClicked(ClickEvent _) { if (cardReady) CardRequested?.Invoke(); }
        private void SelectCard(V4ShopCard card) { CardSelected?.Invoke(card); }

    }
}
