using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    public sealed class V4CardShopScreen : MonoBehaviour
    {
        private const string Resource = "UI/Toolkit/CardShop/";
        private V4CardCollection collection;
        private VisualElement details;
        private Label gold, status, nameLabel, category, description;
        private Button buy;
        private Label[] prices;
        private V4ShopCard selected;

        public void Setup(PanelSettings panel, V4CardCollection cards, Action back)
        {
            collection = cards;
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>(Resource + "CardShop");
            VisualElement root = document.rootVisualElement;
            GameText.LocalizeTree(root);
            root.EnableInClassList("shop-language-en", GameText.IsEnglish);
            var viewport = root.Q("ShopViewport");
            var artboard = root.Q("ShopArtboard");
            viewport.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float scale = Mathf.Min(evt.newRect.width / 750f, evt.newRect.height / 1334f);
                artboard.style.scale = new Scale(new Vector3(scale, scale, 1f));
            });
            details = root.Q("ShopDetails");
            gold = root.Q<Label>("ShopGold");
            status = root.Q<Label>("ShopStatus");
            nameLabel = root.Q<Label>("ShopName");
            category = root.Q<Label>("ShopCategory");
            description = root.Q<Label>("ShopDescription");
            buy = root.Q<Button>("ShopBuy");
            buy.clicked += Buy;
            root.Q<Button>("ShopCloseDetails").clicked += () => details.style.display = DisplayStyle.None;
            root.Q<Button>("Shop_BackButton").clicked += back;
            BuildGrid(root.Q<ScrollView>("ShopCardGrid"));
            Refresh();
        }

        private void BuildGrid(ScrollView grid)
        {
            V4ShopCard[] cards = collection.Catalog.cards;
            prices = new Label[cards.Length];
            VisualElement row = null;
            for (int i = 0; i < cards.Length; i++)
            {
                if (i % 3 == 0)
                {
                    row = new VisualElement();
                    row.AddToClassList("shop-row");
                    grid.Add(row);
                }

                V4ShopCard card = cards[i];
                var button = new Button(() => Open(card)) { name = card.id };
                button.AddToClassList("shop-card");
                button.AddToClassList(card.rarity == "史诗" ? "shop-card--epic" :
                    card.rarity == "稀有" ? "shop-card--rare" : "shop-card--common");
                var title = new Label(GameText.Tr(card.name)) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("shop-card-title");
                button.Add(title);
                var icon = new Label { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("shop-card-icon");
                var texture = string.IsNullOrEmpty(card.icon) ? null : Resources.Load<Texture2D>(Resource + "Layers/" + card.icon);
                if (texture == null) icon.text = "◇";
                else icon.style.backgroundImage = new StyleBackground(texture);
                button.Add(icon);
                var plate = new VisualElement { pickingMode = PickingMode.Ignore };
                plate.AddToClassList("shop-price");
                var coin = new VisualElement { pickingMode = PickingMode.Ignore };
                coin.AddToClassList("shop-coin");
                plate.Add(coin);
                prices[i] = new Label { pickingMode = PickingMode.Ignore };
                plate.Add(prices[i]);
                button.Add(plate);
                row.Add(button);
            }
        }

        private void Open(V4ShopCard card)
        {
            selected = card;
            nameLabel.text = GameText.Tr(card.name);
            category.text = GameText.Tr(card.category) + " · " + GameText.Tr(card.rarity);
            description.text = GameText.Tr(card.description);
            status.text = card.status == "needs_redesign" ? GameText.Tr("待重设计") : !card.implemented ? GameText.Tr("效果开发中") : string.Empty;
            UpdatePurchaseButton();
            details.style.display = DisplayStyle.Flex;
        }

        private void Buy()
        {
            collection.TryPurchase(selected, out string message);
            status.text = message;
            Refresh();
            UpdatePurchaseButton();
        }

        private void UpdatePurchaseButton()
        {
            bool owned = collection.IsUnlocked(selected);
            buy.text = owned ? GameText.Tr("已拥有") : !selected.implemented ? GameText.Tr("暂不可购买") : GameText.Format("购买 · {0} 金币", selected.price);
            buy.SetEnabled(!owned && selected.implemented && selected.canDraw && collection.Gold >= selected.price);
            if (!owned && selected.implemented && collection.Gold < selected.price) status.text = GameText.Tr("金币不足");
        }

        private void Refresh()
        {
            gold.text = collection.Gold.ToString();
            for (int i = 0; i < prices.Length; i++)
            {
                V4ShopCard card = collection.Catalog.cards[i];
                prices[i].text = collection.IsUnlocked(card) ? GameText.Tr("已拥有") : card.price.ToString();
            }
        }
    }
}
