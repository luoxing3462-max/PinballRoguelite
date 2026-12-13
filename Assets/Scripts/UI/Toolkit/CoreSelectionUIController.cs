using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class CoreSelectionUIController : MonoBehaviour
    {
        private sealed class CardBinding
        {
            public TriggerId TriggerId;
            public VisualElement Card;
            public VisualElement Background;
            public VisualElement Ribbon;
            public Label Title;
            public Label Description;
            public VisualElement Check;
        }

        [SerializeField] private UIDocument _document;
        [SerializeField] private CoreSelectionArtCatalog _artCatalog;

        private readonly List<CardBinding> _cards = new List<CardBinding>();
        private readonly List<EventCallback<ClickEvent>> _cardHandlers = new List<EventCallback<ClickEvent>>();
        private readonly Dictionary<TriggerId, TriggerDefinition> _offers = new Dictionary<TriggerId, TriggerDefinition>();
        private VisualElement _root;
        private VisualElement _background;
        private VisualElement _header;
        private VisualElement _confirmBackground;
        private Label _selectionCount;
        private Button _confirmButton;
        private Action<TriggerId> _confirmed;
        private TriggerId? _selected;
        private bool _bound;
        private bool _choiceMade;

        private void Awake()
        {
            if (_document == null) _document = GetComponent<UIDocument>();
        }

        // code-gate: semantic-boundary=UIDocument-lifecycle
        private void OnEnable()
        {
            Bind();
        }

        private void OnDisable()
        {
            Unbind();
            _offers.Clear();
            _confirmed = null;
            _selected = null;
            _choiceMade = false;
        }

        public bool TryInitialize(IReadOnlyList<TriggerDefinition> offers, Action<TriggerId> confirmed, bool showOpeningHeader = true)
        {
            if (!Bind() || _artCatalog == null || offers == null || offers.Count != 4 || confirmed == null)
                return false;

            _offers.Clear();
            foreach (TriggerDefinition offer in offers)
            {
                if (offer == null || !IsOpeningCore(offer.Id) || _offers.ContainsKey(offer.Id)) return false;
                _offers.Add(offer.Id, offer);
            }
            if (_offers.Count != 4) return false;

            _confirmed = confirmed;
            _selected = null;
            _choiceMade = false;
            ApplyStaticArtwork();
            _header.style.display = showOpeningHeader ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (CardBinding card in _cards)
            {
                card.Card.SetEnabled(true);
                BindOffer(card, _offers[card.TriggerId]);
            }
            RefreshSelection();
            Show();
            return true;
        }

        public void Show()
        {
            if (!Bind()) return;
            _root.style.display = DisplayStyle.Flex;
        }

        public void Hide()
        {
            if (_root != null) _root.style.display = DisplayStyle.None;
        }

        /// <summary>
        /// Mirrors the authored card/confirm click path for the battle reward overlay.
        /// This is only used as a fallback when another full-screen runtime panel consumes
        /// the UI Toolkit pointer event before it reaches this document.
        /// </summary>
        public bool TryProcessScreenPosition(Vector2 screenPosition)
        {
            if (_choiceMade || _root == null || _root.panel == null || _root.resolvedStyle.display == DisplayStyle.None)
                return false;

            // Input.mousePosition uses a bottom-left origin; the Toolkit panel uses top-left.
            screenPosition.y = Screen.height - screenPosition.y;
            Vector2 panelPosition = RuntimePanelUtils.ScreenToPanel(_root.panel, screenPosition);
            foreach (CardBinding card in _cards)
            {
                if (!card.Card.enabledInHierarchy || !card.Card.worldBound.Contains(panelPosition)) continue;
                Select(card.TriggerId);
                return true;
            }

            if (_confirmButton != null && _confirmButton.enabledInHierarchy && _confirmButton.worldBound.Contains(panelPosition))
            {
                Confirm();
                return true;
            }

            return false;
        }

        private bool Bind()
        {
            if (_bound) return true;
            if (_document == null || _document.rootVisualElement == null) return false;

            _root = _document.rootVisualElement.Q<VisualElement>("CoreSelectionUI") ?? _document.rootVisualElement;
            _background = _root.Q<VisualElement>("CoreSelectionBackground");
            _header = _root.Q<VisualElement>("CoreSelectionHeader");
            _selectionCount = _root.Q<Label>("CoreSelectionConfirmLabel");
            _confirmButton = _root.Q<Button>("ConfirmButtonGroup");
            _confirmBackground = _root.Q<VisualElement>("ConfirmButtonBackground");
            if (_background == null || _header == null || _selectionCount == null || _confirmButton == null || _confirmBackground == null)
                return false;

            AddCard("ExplosionCoreCard", TriggerId.Explosion);
            AddCard("LightningCoreCard", TriggerId.Lightning);
            AddCard("BurnCoreCard", TriggerId.Burn);
            AddCard("LifestealCoreCard", TriggerId.Lifesteal);
            if (_cards.Count != 4)
            {
                _cards.Clear();
                return false;
            }

            foreach (CardBinding card in _cards)
            {
                CardBinding capturedCard = card;
                EventCallback<ClickEvent> handler = _ => Select(capturedCard.TriggerId);
                card.Card.RegisterCallback(handler);
                _cardHandlers.Add(handler);
            }
            _confirmButton.clicked += Confirm;
            _bound = true;
            return true;
        }

        private void AddCard(string name, TriggerId triggerId)
        {
            VisualElement card = _root.Q<VisualElement>(name);
            if (card == null) return;
            // Selection is communicated by the authored checkmark. These are pointer-only cards,
            // so suppress UI Toolkit's default keyboard focus ring rather than drawing a second
            // green frame around the selected artwork.
            card.focusable = false;
            VisualElement background = card.Q<VisualElement>("CardBackground");
            VisualElement ribbon = card.Q<VisualElement>("CardTitleRibbon");
            Label title = card.Q<Label>("CardTitleText");
            Label description = card.Q<Label>("CardDescription");
            VisualElement check = card.Q<VisualElement>("CardSelectionCheck");
            if (background == null || ribbon == null || title == null || description == null || check == null) return;
            _cards.Add(new CardBinding
            {
                TriggerId = triggerId,
                Card = card,
                Background = background,
                Ribbon = ribbon,
                Title = title,
                Description = description,
                Check = check
            });
        }

        private void Unbind()
        {
            if (_bound)
            {
                for (int index = 0; index < _cards.Count && index < _cardHandlers.Count; index++)
                    _cards[index].Card.UnregisterCallback(_cardHandlers[index]);
                if (_confirmButton != null) _confirmButton.clicked -= Confirm;
            }
            _cards.Clear();
            _cardHandlers.Clear();
            _bound = false;
        }

        private void ApplyStaticArtwork()
        {
            _background.style.backgroundImage = new StyleBackground(_artCatalog.Background);
            _header.style.backgroundImage = new StyleBackground(_artCatalog.Header);
            _confirmBackground.style.backgroundImage = new StyleBackground(_artCatalog.ConfirmButton);
        }

        private void BindOffer(CardBinding card, TriggerDefinition definition)
        {
            card.Background.style.backgroundImage = new StyleBackground(_artCatalog.GetCard(card.TriggerId));
            card.Ribbon.style.backgroundImage = new StyleBackground(_artCatalog.GetRibbon(card.TriggerId));
            card.Check.style.backgroundImage = new StyleBackground(_artCatalog.SelectionCheck);
            card.Title.text = definition.DisplayName;
            card.Description.text = definition.Description;
        }

        private void Select(TriggerId triggerId)
        {
            if (_choiceMade || !_offers.ContainsKey(triggerId)) return;
            _selected = triggerId;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            bool hasSelection = _selected.HasValue;
            _selectionCount.text = hasSelection ? "已选择 1/1" : "请选择 0/1";
            _confirmButton.SetEnabled(hasSelection && !_choiceMade);
            foreach (CardBinding card in _cards)
            {
                bool selected = hasSelection && card.TriggerId == _selected.Value;
                card.Check.style.display = selected ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void Confirm()
        {
            if (_choiceMade || !_selected.HasValue || _confirmed == null) return;
            _choiceMade = true;
            _confirmButton.SetEnabled(false);
            foreach (CardBinding card in _cards) card.Card.SetEnabled(false);
            TriggerId selected = _selected.Value;
            Action<TriggerId> confirmed = _confirmed;
            Hide();
            confirmed.Invoke(selected);
        }

        private static bool IsOpeningCore(TriggerId triggerId)
        {
            return triggerId == TriggerId.Explosion || triggerId == TriggerId.Lightning ||
                   triggerId == TriggerId.Burn || triggerId == TriggerId.Lifesteal;
        }
    }
}
