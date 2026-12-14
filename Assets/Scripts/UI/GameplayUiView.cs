using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PinballRoguelite
{
    public sealed class GameplayUiView : MonoBehaviour
    {
        [Header("Combat bindings")]
        [SerializeField] private CombatDisplay _combatDisplay;
        [SerializeField] private BattleArtTheme _artTheme;
        [SerializeField] private RectTransform _battleInfo;
        [SerializeField] private RectTransform _playerAvatarPlaceholder;
        [SerializeField] private TMP_Text _playerNameText;
        [SerializeField] private TMP_Text _attackPreviewText;
        [SerializeField] private RectTransform _enemyAvatarPlaceholder;
        [SerializeField] private TMP_Text _enemyNameText;
        [SerializeField] private Image _enemyHealthFill;
        [SerializeField] private TMP_Text _enemyHealthText;
        [SerializeField] private RectTransform _progressLine;
        [SerializeField] private TMP_Text _encounterTitleText;
        [SerializeField] private TMP_Text _scoreText;
        [SerializeField] private TMP_Text _remainingShotsText;

        [Header("Board and launch bindings")]
        [SerializeField] private RectTransform _playfield;
        [SerializeField] private PlayfieldPhysicsHost _playfieldPhysicsRoot;
        [SerializeField] private TMP_Text _boardHintText;
        [SerializeField] private Button _normalMarbleButton;
        [SerializeField] private Button _splitMarbleButton;
        [SerializeField] private Button _launchButton;
        [SerializeField] private LaunchHoldButton _launchHoldButton;
        [SerializeField] private Image _chargeFill;
        [SerializeField] private TMP_Text _chargeValueText;
        [SerializeField] private TMP_Text _launchButtonText;

        [Header("Feedback bindings")]
        [SerializeField] private TMP_Text _hitFeedbackText;
        [SerializeField] private TMP_Text _damageFeedbackText;
        [SerializeField] private TMP_Text _settlementFeedbackText;
        private TMP_Text _effectStatusText;

        [Header("Result bindings")]
        [SerializeField] private GameObject _resultOverlay;
        [SerializeField] private GameObject _victoryPanel;
        [SerializeField] private TMP_Text _victoryTitleText;
        [SerializeField] private TMP_Text _victoryMessageText;
        [SerializeField] private TMP_Text _victoryScoreText;
        [SerializeField] private Button _victoryPrimaryButton;
        [SerializeField] private TMP_Text _victoryPrimaryText;
        [SerializeField] private GameObject _defeatPanel;
        [SerializeField] private TMP_Text _defeatTitleText;
        [SerializeField] private TMP_Text _defeatMessageText;
        [SerializeField] private TMP_Text _defeatScoreText;
        [SerializeField] private Button _defeatRetryButton;
        [SerializeField] private TMP_Text _defeatRetryText;
        [SerializeField] private Button _defeatRestartButton;
        [SerializeField] private TMP_Text _defeatRestartText;

        [Header("State colors")]
        [SerializeField] private Color _normalSelectedColor = new Color(0.05f, 0.55f, 0.95f, 1f);
        [SerializeField] private Color _splitSelectedColor = new Color(0.93f, 0.33f, 0.61f, 1f);
        [SerializeField] private Color _unselectedColor = new Color(0.12f, 0.16f, 0.25f, 1f);

        private bool _initialized;
        private CanvasGroup _legacyPresentationGroup;
        private Canvas _legacyInputBridgeCanvas;
        private bool _legacyInputBridgeEnabled;
        private MarbleDefinition _firstMarble;
        private MarbleDefinition _secondMarble;

        public CombatDisplay CombatDisplay => _combatDisplay;
        public BattleArtCatalog ArtCatalog => _artTheme != null ? _artTheme.Catalog : null;
        public RectTransform BattleInfo => _battleInfo;
        public RectTransform PlayerAvatarPlaceholder => _playerAvatarPlaceholder;
        public TMP_Text PlayerNameText => _playerNameText;
        public TMP_Text AttackPreviewText => _attackPreviewText;
        public RectTransform EnemyAvatarPlaceholder => _enemyAvatarPlaceholder;
        public TMP_Text EnemyNameText => _enemyNameText;
        public Image EnemyHealthFill => _enemyHealthFill;
        public TMP_Text EnemyHealthText => _enemyHealthText;
        public bool UsesLegacyInputBridge => _legacyInputBridgeEnabled;
        public RectTransform ProgressLine => _progressLine;
        public TMP_Text EncounterTitleText => _encounterTitleText;
        public TMP_Text ScoreText => _scoreText;
        public TMP_Text RemainingShotsText => _remainingShotsText;
        public TMP_Text DamageFeedbackText => _damageFeedbackText;
        public RectTransform Playfield => _playfield;
        public Transform PlayfieldPhysicsRoot => _playfieldPhysicsRoot != null ? _playfieldPhysicsRoot.transform : null;

        /// <summary>
        /// Converts the editable BoardRoot rect into the world camera viewport. The 40/27 pixel
        /// inset is the frame's art-only rim; board physics continues to use its own world bounds.
        /// </summary>
        public Rect GetBoardViewport()
        {
            if (_playfield == null || Screen.width <= 0 || Screen.height <= 0)
                return new Rect(40f / 750f, 1f - 1113f / 1334f, 670f / 750f, 660f / 1334f);

            var canvas = _playfield.GetComponentInParent<Canvas>();
            var eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            var localRect = _playfield.rect;
            var scaleX = localRect.width / 724f;
            var scaleY = localRect.height / 714f;
            var minimum = new Vector3(localRect.xMin + 40f * scaleX, localRect.yMax - 687f * scaleY, 0f);
            var maximum = new Vector3(localRect.xMin + 710f * scaleX, localRect.yMax - 27f * scaleY, 0f);
            var screenMinimum = RectTransformUtility.WorldToScreenPoint(eventCamera, _playfield.TransformPoint(minimum));
            var screenMaximum = RectTransformUtility.WorldToScreenPoint(eventCamera, _playfield.TransformPoint(maximum));
            return Rect.MinMaxRect(
                Mathf.Clamp01(Mathf.Min(screenMinimum.x, screenMaximum.x) / Screen.width),
                Mathf.Clamp01(Mathf.Min(screenMinimum.y, screenMaximum.y) / Screen.height),
                Mathf.Clamp01(Mathf.Max(screenMinimum.x, screenMaximum.x) / Screen.width),
                Mathf.Clamp01(Mathf.Max(screenMinimum.y, screenMaximum.y) / Screen.height));
        }

        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            if (_artTheme == null) _artTheme = GetComponent<BattleArtTheme>();
            _combatDisplay.Initialize(this);
            _resultOverlay.SetActive(false);
        }

        /// <summary>
        /// Keeps this legacy view available as the board's physics and result-overlay host while
        /// allowing the UI Toolkit battle view to own the visible, clickable battle presentation.
        /// </summary>
        public void SetLegacyPresentationVisible(bool visible)
        {
            CanvasGroup presentationGroup = GetLegacyPresentationGroup();

            presentationGroup.alpha = visible ? 1f : 0f;
            if (visible)
            {
                presentationGroup.interactable = true;
                presentationGroup.blocksRaycasts = true;
            }
        }

        /// <summary>
        /// Uses the legacy UGUI controls as an invisible input bridge while BattleUI_V2 supplies
        /// the artwork. The controls share the same authored PSD rectangles as the V2 buttons.
        /// </summary>
        public void SetLegacyInputBridgeEnabled(bool enabled)
        {
            CanvasGroup presentationGroup = GetLegacyPresentationGroup();
            _legacyInputBridgeEnabled = enabled;
            if (enabled) EnsureLegacyInputBridgeCanvas();
            presentationGroup.interactable = enabled;
            presentationGroup.blocksRaycasts = enabled;
        }

        private CanvasGroup GetLegacyPresentationGroup()
        {
            if (_legacyPresentationGroup == null) _legacyPresentationGroup = GetComponent<CanvasGroup>();
            if (_legacyPresentationGroup == null) _legacyPresentationGroup = gameObject.AddComponent<CanvasGroup>();
            return _legacyPresentationGroup;
        }

        private void EnsureLegacyInputBridgeCanvas()
        {
            if (_legacyInputBridgeCanvas == null) _legacyInputBridgeCanvas = GetComponent<Canvas>();
            if (_legacyInputBridgeCanvas == null) _legacyInputBridgeCanvas = gameObject.AddComponent<Canvas>();
            if (GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();

            _legacyInputBridgeCanvas.overrideSorting = true;
            _legacyInputBridgeCanvas.sortingOrder = 100;
        }

        public void BindInput(Action normalSelected, Action splitSelected, Action chargeStarted, Action chargeReleased)
        {
            _normalMarbleButton.onClick.RemoveAllListeners();
            _splitMarbleButton.onClick.RemoveAllListeners();
            _normalMarbleButton.onClick.AddListener(() => normalSelected?.Invoke());
            _splitMarbleButton.onClick.AddListener(() => splitSelected?.Invoke());
            _launchHoldButton.Pressed = chargeStarted;
            _launchHoldButton.Released = chargeReleased;
        }

        /// <summary>
        /// Keeps the visible BattleUI_V2 controls usable when a UI Toolkit panel is layered above
        /// the legacy UGUI event system. These checks use the same authored UGUI rectangles that
        /// sit underneath the V2 artwork; no static layout is calculated in code.
        /// </summary>
        public bool IsPointerOverNormalMarbleButton(Vector2 screenPosition)
        {
            return IsPointerOver(_normalMarbleButton, screenPosition);
        }

        public bool IsPointerOverSplitMarbleButton(Vector2 screenPosition)
        {
            return IsPointerOver(_splitMarbleButton, screenPosition);
        }

        public bool IsPointerOverLaunchButton(Vector2 screenPosition)
        {
            return IsPointerOver(_launchButton, screenPosition);
        }

        /// <summary>
        /// ResultOverlay is hosted by the legacy UGUI layer. Expose its authored button
        /// rectangle so GameplayScreen can provide the same input fallback used by battle controls.
        /// </summary>
        public bool IsPointerOverVictoryPrimaryButton(Vector2 screenPosition)
        {
            return IsPointerOver(_victoryPrimaryButton, screenPosition);
        }

        private static bool IsPointerOver(Button button, Vector2 screenPosition)
        {
            return button != null && button.interactable && button.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(button.transform as RectTransform, screenPosition, null);
        }

        public void ConfigureMarbleButtons(MarbleDefinition first, MarbleDefinition second)
        {
            _firstMarble = first;
            _secondMarble = second;
            ConfigureMarbleButton(_normalMarbleButton, first);
            ConfigureMarbleButton(_splitMarbleButton, second);
        }

        public void SetBoardHint(string value)
        {
            _boardHintText.text = value;
        }

        public void SetCharge(float value, bool isCharging)
        {
            var normalized = Mathf.Clamp01(value / 100f);
            _chargeFill.rectTransform.anchorMax = new Vector2(normalized, 1f);
            _chargeValueText.text = isCharging ? GameText.Format("蓄力 {0}%", Mathf.RoundToInt(value)) : GameText.Tr("蓄力");
        }

        public void SetLaunchLabel(string value)
        {
            _launchButtonText.text = value;
        }

        public void SetControls(string selectedKind, bool disabled, bool canLaunch)
        {
            _normalMarbleButton.interactable = !disabled;
            _splitMarbleButton.interactable = !disabled;
            _launchButton.interactable = !disabled && canLaunch;
            SetMarbleButtonVisual(_normalMarbleButton, selectedKind == _firstMarble.Id, _firstMarble.Color);
            SetMarbleButtonVisual(_splitMarbleButton, selectedKind == _secondMarble.Id, _secondMarble.Color);
        }

        public void ShowHitFeedback(string value)
        {
            _hitFeedbackText.text = value;
        }

        public void ShowDamageFeedback(string value)
        {
            _damageFeedbackText.text = value;
        }

        public void ShowSettlementFeedback(string value)
        {
            _settlementFeedbackText.text = value;
        }

        public void SetEffectStatus(string value)
        {
            if (_effectStatusText != null) _effectStatusText.text = value;
        }

        private static void ConfigureMarbleButton(Button button, MarbleDefinition definition)
        {
            if (button.image.sprite == null) button.image.color = definition.Color;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = definition.DisplayName;
        }

        private void SetMarbleButtonVisual(Button button, bool selected, Color accent)
        {
            if (button == null || button.image == null) return;
            if (button.image.sprite == null)
            {
                button.image.color = selected ? accent : _unselectedColor;
                return;
            }

            button.image.color = selected ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
        }

        internal void AddVictoryAd(string text, System.Func<System.Threading.Tasks.Task<StoreResult>> watch)
        {
            var button = UiFactory.CreateButton("StoreBattleAd", _victoryPanel.transform, text,
                new Color(.33f, .22f, .52f), 19, new Vector2(.19f, .29f), new Vector2(.81f, .38f),
                Vector2.zero, Vector2.zero);
            button.onClick.AddListener(async () =>
            {
                button.interactable = false;
                var result = await watch();
                if (button == null) return;
                var label = button.GetComponentInChildren<Text>();
                label.text = StoreScreenController.ResultMessage(result);
                button.interactable = result == StoreResult.Cancelled || result == StoreResult.Failed;
            });
        }

        public void ShowResult(bool success, bool boss, int currentScore, int target, Action continuePressed,
            Action retryPressed, Action restartPressed, bool v4 = false, string goldSummary = null, int levelId = 0)
        {
            _resultOverlay.SetActive(true);
            _victoryPanel.SetActive(success);
            _defeatPanel.SetActive(!success);
            if (success)
            {
                _victoryTitleText.text = boss ? GameText.Tr("冒险完成！") : GameText.Tr("关卡通过");
                _victoryTitleText.color = boss ? GamePalette.Yellow : GamePalette.Green;
                if (goldSummary != null) _victoryMessageText.fontSize = 24;
                _victoryMessageText.text = goldSummary ?? (boss
                    ? "最终 Boss 已被击败，所有路线汇聚成了胜利。"
                    : "目标积分已达成，选择一项强化后返回地图继续前进。");
                _victoryScoreText.text = v4 ? GameText.Format("剩余弹药  {0}", currentScore) : GameText.Format("关卡得分  {0} / {1}", currentScore, target);
                _victoryPrimaryText.text = boss ? (v4 ? GameText.Tr("返回主页") : GameText.Tr("再来一局")) : GameText.Tr("选择强化");
                if (levelId > 0)
                {
                    _victoryTitleText.text = $"LEVEL {levelId}  {GameText.Tr("关卡通过")}";
                    _victoryPrimaryText.text = GameText.IsEnglish ? "Next Level" : "确定";
                }
                _victoryPrimaryButton.onClick.RemoveAllListeners();
                _victoryPrimaryButton.onClick.AddListener(() =>
                {
                    if (boss) restartPressed?.Invoke();
                    else continuePressed?.Invoke();
                });
                return;
            }

            _defeatTitleText.text = (levelId > 0 ? $"LEVEL {levelId}  " : "") + GameText.Tr("挑战失败");
            if (goldSummary != null) _defeatMessageText.fontSize = 24;
            _defeatMessageText.text = goldSummary ?? (v4 ? GameText.Tr("弹药已经用完，场上还有存活怪物。") : "玩家生命值已经归零，调整弹珠路线后再试一次。");
            _defeatScoreText.text = v4 ? GameText.Format("剩余弹药  {0}", 0) : GameText.Format("关卡得分  {0} / {1}", currentScore, target);
            _defeatRetryButton.gameObject.SetActive(!v4);
            _defeatRetryText.text = GameText.Tr("重新挑战");
            _defeatRestartText.text = v4 ? GameText.Tr("返回主页") : GameText.Tr("重新开始冒险");
            _defeatRetryButton.onClick.RemoveAllListeners();
            _defeatRestartButton.onClick.RemoveAllListeners();
            _defeatRetryButton.onClick.AddListener(() => retryPressed?.Invoke());
            _defeatRestartButton.onClick.AddListener(() => restartPressed?.Invoke());
        }
    }
}
