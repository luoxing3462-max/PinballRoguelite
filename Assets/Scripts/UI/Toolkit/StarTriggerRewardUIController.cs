using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class StarTriggerRewardUIController : MonoBehaviour
    {
        [SerializeField] private UIDocument _document;
        [SerializeField] private RewardArtCatalog _artCatalog;

        private readonly List<TriggerDefinition> _offers = new List<TriggerDefinition>();
        private readonly List<Button> _cards = new List<Button>();
        private readonly List<Action> _handlers = new List<Action>();
        private VisualElement _root;
        private VisualElement _background;
        private VisualElement _title;
        private Label _heading;
        private Label _subheading;
        private Action<TriggerDefinition> _chosen;
        private bool _bound;
        private bool _choiceMade;

        private void Awake()
        {
            if (_document == null) _document = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            // A UIDocument can attach after this component enables; gameplay retries the
            // explicit initialization boundary until all UXML card bindings are available.
            Bind();
        }

        private void OnDisable()
        {
            Unbind();
            _offers.Clear();
            _chosen = null;
            _choiceMade = false;
        }

        public bool TryInitialize(IReadOnlyList<TriggerDefinition> offers, Action<TriggerDefinition> chosen, bool isUpgrade = false)
        {
            if (!Bind() || _background == null || _title == null || _artCatalog == null || _cards.Count < 3)
                return false;
            if (offers == null || offers.Count != 3) throw new ArgumentException("Star trigger reward needs exactly three offers.", nameof(offers));
            if (chosen == null) return false;

            _offers.Clear();
            _offers.AddRange(offers);
            _chosen = chosen;
            _choiceMade = false;
            _root.RemoveFromClassList("core-choice");
            SetHeading(isUpgrade ? "★ 选择一个特殊柱升级 ★" : "★ 选择一个特殊触发器 ★",
                isUpgrade ? "选择类型后，升级当前等级最低的同类柱（最高 Lv.3）" : "点击卡片即可安装到智能推荐碰撞柱");
            SetCardVisible(3, false);
            ApplyStaticArtwork();
            for (int index = 0; index < 3; index++)
            {
                _cards[index].SetEnabled(true);
                BindOffer(index, _offers[index], isUpgrade);
            }
            Show();
            return true;
        }

        public bool TryInitializeCore(IReadOnlyList<TriggerDefinition> offers, Action<TriggerId> chosen)
        {
            if (!Bind() || _background == null || _title == null || _artCatalog == null || _cards.Count < 4 || offers == null || offers.Count != 4 || chosen == null)
                return false;
            _offers.Clear();
            _offers.AddRange(offers);
            _chosen = definition => chosen(definition.Id);
            _choiceMade = false;
            _root.AddToClassList("core-choice");
            SetHeading("选择本局核心触发器", "获得 1 颗 Lv.1 特殊柱，系统将安装到高收益位置");
            ApplyStaticArtwork();
            for (int index = 0; index < 4; index++)
            {
                SetCardVisible(index, true);
                _cards[index].SetEnabled(true);
                BindOffer(index, _offers[index]);
            }
            Show();
            return true;
        }

        /// <summary>
        /// Uses the same card-selection path as a UI Toolkit Button click, but accepts a
        /// screen-space pointer position. GameplayScreen uses this only as a fallback when
        /// another full-screen panel consumes the UI Toolkit click event.
        /// </summary>
        public bool TryChooseAtScreenPosition(Vector2 screenPosition)
        {
            if (_choiceMade || _root == null || _root.panel == null || _root.resolvedStyle.display == DisplayStyle.None) return false;
            Vector2 panelPosition = RuntimePanelUtils.ScreenToPanel(_root.panel, screenPosition);
            for (int index = 0; index < _cards.Count; index++)
                if (_cards[index].enabledInHierarchy && _cards[index].worldBound.Contains(panelPosition)) return Choose(index);
            return false;
        }

        public void Show()
        {
            if (!Bind()) return;
            if (_root != null) _root.style.display = DisplayStyle.Flex;
        }

        public void Hide()
        {
            if (_root != null) _root.style.display = DisplayStyle.None;
        }

        private bool Bind()
        {
            if (_bound) return true;
            if (_document == null || _document.rootVisualElement == null) return false;

            _cards.Clear();
            _handlers.Clear();
            _root = _document.rootVisualElement.Q<VisualElement>("star-trigger-reward-root") ?? _document.rootVisualElement;
            _background = _root.Q<VisualElement>("trigger-reward-background");
            _title = _root.Q<VisualElement>("trigger-reward-title");
            _heading = _root.Q<Label>("trigger-reward-heading");
            _subheading = _root.Q<Label>("trigger-reward-subheading");
            for (int index = 0; index < 4; index++)
            {
                Button card = _root.Q<Button>($"trigger-reward-card-{index}");
                if (card != null) _cards.Add(card);
            }
            if (_background == null || _title == null || _heading == null || _subheading == null || _cards.Count < 3)
            {
                _cards.Clear();
                return false;
            }
            foreach (Button card in _cards)
                if (!HasCardBindings(card))
                {
                    _cards.Clear();
                    return false;
                }
            for (int index = 0; index < _cards.Count; index++)
            {
                int cardIndex = index;
                Action handler = () => Choose(cardIndex);
                _cards[index].clicked += handler;
                _handlers.Add(handler);
            }
            _bound = true;
            return true;
        }

        private static bool HasCardBindings(Button card)
        {
            return card.Q<VisualElement>("trigger-reward-card-art") != null && card.Q<Label>("trigger-reward-icon") != null &&
                   card.Q<Label>("trigger-reward-name") != null && card.Q<Label>("trigger-reward-description") != null;
        }

        private void Unbind()
        {
            if (_bound)
                for (int index = 0; index < _cards.Count && index < _handlers.Count; index++)
                    _cards[index].clicked -= _handlers[index];
            _cards.Clear();
            _handlers.Clear();
            _bound = false;
        }

        private void ApplyStaticArtwork()
        {
            _background.style.backgroundImage = new StyleBackground(_artCatalog.Background);
            _title.style.backgroundImage = new StyleBackground(_artCatalog.Title);
        }

        private void BindOffer(int index, TriggerDefinition offer, bool isUpgrade = false)
        {
            Button card = _cards[index];
            VisualElement art = card.Q<VisualElement>("trigger-reward-card-art");
            Label icon = card.Q<Label>("trigger-reward-icon");
            Label name = card.Q<Label>("trigger-reward-name");
            Label description = card.Q<Label>("trigger-reward-description");
            RunEffectId cardArt = index == 0 ? RunEffectId.AttackUp : index == 1 ? RunEffectId.CollisionUp : RunEffectId.Heal;
            art.style.backgroundImage = new StyleBackground(_artCatalog.GetCard(cardArt));
            icon.text = offer.TemporaryIconText;
            name.text = isUpgrade ? offer.DisplayName + " 升级" : offer.DisplayName;
            description.text = isUpgrade ? "提升至下一等级（最高 Lv.3）" : offer.Description;
        }

        private void SetCardVisible(int index, bool visible)
        {
            if (index < 0 || index >= _cards.Count) return;
            _cards[index].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SetHeading(string heading, string subheading)
        {
            _heading.text = heading;
            _subheading.text = subheading;
        }

        private bool Choose(int index)
        {
            if (_choiceMade || index < 0 || index >= _offers.Count || _chosen == null) return false;
            _choiceMade = true;
            foreach (Button card in _cards) card.SetEnabled(false);
            TriggerDefinition offer = _offers[index];
            Action<TriggerDefinition> chosen = _chosen;
            Hide();
            chosen.Invoke(offer);
            return true;
        }
    }
}
