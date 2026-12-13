using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class RewardUIController : MonoBehaviour
    {
        [SerializeField] private UIDocument _document;
        [SerializeField] private RewardArtCatalog _artCatalog;

        private readonly List<EffectOffer> _offers = new List<EffectOffer>();
        private readonly List<Button> _cards = new List<Button>();
        private readonly List<VisualElement> _checks = new List<VisualElement>();
        private readonly List<Action> _cardHandlers = new List<Action>();
        private VisualElement _root;
        private VisualElement _background;
        private VisualElement _title;
        private Button _confirmButton;
        private Action<RunEffectId> _confirmed;
        private int _selectedIndex = -1;
        private bool _handlersAttached;

        private void Awake()
        {
            if (_document == null) _document = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            BindVisualElements();
        }

        private void OnDisable()
        {
            UnbindVisualElements();
            _confirmed = null;
            _offers.Clear();
            _selectedIndex = -1;
        }

        public void Initialize(string title, string subtitle, IReadOnlyList<EffectOffer> offers, Action<RunEffectId> confirmed)
        {
            BindVisualElements();
            if (_root == null || _background == null || _title == null || _confirmButton == null || _cards.Count != 3 || _checks.Count != 3 || _artCatalog == null)
                throw new MissingReferenceException("RewardUI requires its UIDocument, UXML elements and reward art catalog bindings.");
            if (offers == null || offers.Count != 3)
                throw new ArgumentException("RewardUI needs exactly three reward offers.", nameof(offers));

            _offers.Clear();
            _offers.AddRange(offers);
            _confirmed = confirmed;
            _selectedIndex = -1;
            ApplyStaticArtwork();
            for (int index = 0; index < _cards.Count; index++)
                BindOffer(index, _offers[index]);
            RefreshSelection();
            Show();
        }

        public void Show()
        {
            BindVisualElements();
            if (_root != null) _root.style.display = DisplayStyle.Flex;
        }

        public void Hide()
        {
            if (_root != null) _root.style.display = DisplayStyle.None;
        }

        private void BindVisualElements()
        {
            if (_handlersAttached || _document == null) return;
            _root = _document.rootVisualElement.Q<VisualElement>("reward-root") ?? _document.rootVisualElement;
            _background = _root.Q<VisualElement>("reward-background");
            _title = _root.Q<VisualElement>("reward-title");
            _confirmButton = _root.Q<Button>("reward-confirm-button");
            for (int index = 0; index < 3; index++)
            {
                Button card = _root.Q<Button>($"reward-card-{index}");
                VisualElement check = _root.Q<VisualElement>($"reward-check-{index}");
                if (card != null) _cards.Add(card);
                if (check != null) _checks.Add(check);
            }

            if (_confirmButton == null || _cards.Count != 3 || _checks.Count != 3) return;
            for (int index = 0; index < _cards.Count; index++)
            {
                int cardIndex = index;
                Action handler = () => Select(cardIndex);
                _cards[index].clicked += handler;
                _cardHandlers.Add(handler);
            }
            _confirmButton.clicked += ConfirmSelection;
            _handlersAttached = true;
        }

        private void UnbindVisualElements()
        {
            if (!_handlersAttached) return;
            for (int index = 0; index < _cards.Count && index < _cardHandlers.Count; index++)
                _cards[index].clicked -= _cardHandlers[index];
            if (_confirmButton != null) _confirmButton.clicked -= ConfirmSelection;
            _cards.Clear();
            _checks.Clear();
            _cardHandlers.Clear();
            _handlersAttached = false;
        }

        private void ApplyStaticArtwork()
        {
            _background.style.backgroundImage = new StyleBackground(_artCatalog.Background);
            _title.style.backgroundImage = new StyleBackground(_artCatalog.Title);
            _confirmButton.style.backgroundImage = new StyleBackground(_artCatalog.ConfirmButton);
        }

        private void BindOffer(int index, EffectOffer offer)
        {
            Button card = _cards[index];
            VisualElement cardArt = card.Q<VisualElement>("reward-card-art");
            Label name = card.Q<Label>("reward-name");
            Label description = card.Q<Label>("reward-description");
            VisualElement check = _checks[index];
            cardArt.style.backgroundImage = new StyleBackground(_artCatalog.GetCard(offer.Id));
            name.text = offer.Name;
            description.text = offer.Description;
            check.style.backgroundImage = new StyleBackground(_artCatalog.SelectionCheck);
        }

        private void Select(int index)
        {
            if (index < 0 || index >= _offers.Count) return;
            _selectedIndex = index;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            for (int index = 0; index < _cards.Count; index++)
            {
                bool selected = index == _selectedIndex;
                _cards[index].EnableInClassList("is-selected", selected);
                _checks[index].EnableInClassList("is-hidden", !selected);
            }
            _confirmButton.SetEnabled(_selectedIndex >= 0);
        }

        private void ConfirmSelection()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _offers.Count) return;
            _confirmed?.Invoke(_offers[_selectedIndex].Id);
        }
    }
}
