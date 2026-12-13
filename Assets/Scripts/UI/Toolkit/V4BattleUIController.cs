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
        private Button launchButton;
        private Label goldText;
        private VisualElement ammoStack;
        private VisualElement ammoSlotArt;
        private Label cardChargeText;
        private VisualElement cardOverlay;
        private readonly Button[] rewardButtons = new Button[4];
        private bool cardReady;
        private bool inputLocked;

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
            SetLaunchCharge(false);
            monsterDamageFeedback?.Clear();
            if (launchButton != null)
            {
                launchButton.UnregisterCallback<PointerDownEvent>(OnLaunchPointerDown, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<PointerUpEvent>(OnLaunchPointerUp, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<PointerCancelEvent>(OnLaunchPointerCancel, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<MouseDownEvent>(OnLaunchMouseDown, TrickleDown.TrickleDown);
                launchButton.UnregisterCallback<MouseUpEvent>(OnLaunchMouseUp, TrickleDown.TrickleDown);
                launchButton.clicked -= OnLaunchClicked;
            }
            if (cardButton != null) cardButton.UnregisterCallback<ClickEvent>(OnCardClicked);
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
            if (root != null) GameText.LocalizeTree(root);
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
                launchButton.clicked += OnLaunchClicked;
            }
            if (cardButton != null) cardButton.RegisterCallback<ClickEvent>(OnCardClicked);
        }

        public void SetLevelProgress(BattleLevelType[] levels, int currentLevel)
        {
            var hud = root.Q("top-hud");
            var track = hud.Q("attack-countdown-track");
            hud.Clear();
            hud.Add(track);
            float[] originalCenters = { 271.5f, 320.5f, 368.5f, 417.5f, 474.5f };
            for (int index = 0; index < levels.Length; index++)
            {
                bool boss = levels[index] == BattleLevelType.Boss;
                bool completed = index + 1 < currentLevel;
                bool current = index + 1 == currentLevel;
                var marker = new VisualElement { name = $"level-progress-{index + 1}", pickingMode = PickingMode.Ignore };
                marker.AddToClassList(boss ? "attack-countdown-sword" : "attack-countdown-step");
                if (!boss) marker.AddToClassList(completed || current ? "level-progress-lit" : "step-01");
                marker.EnableInClassList("level-progress-complete", completed);
                marker.EnableInClassList("level-progress-current", current);
                marker.EnableInClassList("level-progress-future-boss", boss && !current && !completed);
                float center = levels.Length == originalCenters.Length ? originalCenters[index] :
                    Mathf.Lerp(originalCenters[0], originalCenters[4], levels.Length == 1 ? 1f : index / (levels.Length - 1f));
                marker.style.left = center - (boss ? 21.5f : 12.5f);
                if (!boss) marker.style.top = 81;
                hud.Add(marker);
            }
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

        private void OnLaunchPointerDown(PointerDownEvent _)
        {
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
            // Some Editor input routes currently forward only PointerUp to this retained-mode
            // button.  StartCharging is idempotent, so calling it here preserves a normal held
            // charge while also turning an up-only short click into a valid minimum-power launch.
            // GameplayScreen owns the authoritative turn, result, and ammo checks. This avoids a
            // stale UI-side lock permanently rejecting a valid player turn after initialization.
            ChargeStarted?.Invoke();
            ChargeReleased?.Invoke();
        }

        private void OnLaunchClicked()
        {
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
