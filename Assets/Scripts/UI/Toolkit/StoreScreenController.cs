using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    internal sealed class StoreScreenController
    {
        private readonly VisualElement root, artboard;
        private readonly ScrollView content;
        private readonly V4CardCollection wallet;
        private readonly StoreRuntime store;
        private readonly Button[] tabs = new Button[3];
        private int page;
        private string expanded;
        private DateTime renderedDay;

        internal StoreScreenController(VisualElement host, V4CardCollection wallet, Action close)
        {
            this.wallet = wallet;
            store = wallet.Store;
            var template = Resources.Load<VisualTreeAsset>("UI/Toolkit/Store/StoreScreen").Instantiate();
            template.style.position = Position.Absolute;
            template.StretchToParentSize();
            host.Add(template);
            root = template.Q("StoreViewport");
            artboard = root.Q("StoreArtboard");
            content = root.Q<ScrollView>("StoreContent");
            var back = root.Q<Button>("StoreBack");
            back.tooltip = L("返回主页", "Return home");
            back.clicked += close;
            root.Q<Label>("StoreTitle").text = L("商城", "Store");
            tabs[0] = BindTab("StoreProductsTab", L("金币与礼包", "Gold & Packs"), 0);
            tabs[1] = BindTab("StoreEventsTab", L("活动中心", "Events"), 1);
            tabs[2] = BindTab("StoreRewardsTab", L("免费奖励", "Free Rewards"), 2);
            root.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var rect = evt.newRect;
                if (!(rect.width > 0) || !(rect.height > 0)) return;
                bool compact = rect.width / rect.height < .43f;
                float width = compact ? 560f : 750f;
                float scale = Mathf.Min(rect.width / width, rect.height / 1020f);
                artboard.style.width = width;
                artboard.style.height = rect.height / scale;
                artboard.style.scale = new Scale(new Vector3(scale, scale, 1));
                artboard.EnableInClassList("store-compact", compact);
            });
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                close();
                evt.StopPropagation();
            });
            root.schedule.Execute(() =>
            {
                if (renderedDay != DateTime.UtcNow.Date || page == 1) Render();
            }).Every(30000);
            store.Changed += Render;
            root.RegisterCallback<DetachFromPanelEvent>(_ => store.Changed -= Render);
            ConfigureTestControls();
            Render();
            back.Focus();
        }

        internal static string L(string zh, string en) => GameText.IsEnglish ? en : zh;

        private Button BindTab(string name, string text, int index)
        {
            var tab = root.Q<Button>(name);
            tab.text = text;
            tab.clicked += () =>
            {
                page = index;
                expanded = null;
                root.Q<Label>("StoreFeedback").text = "";
                content.scrollOffset = Vector2.zero;
                Render();
            };
            return tab;
        }

        private void ConfigureTestControls()
        {
            var dropdown = root.Q<DropdownField>("StoreDeveloperMode");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            dropdown.choices = new()
            {
                L("开发测试 · 关闭", "Dev simulation · Off"),
                L("开发测试 · 成功", "Dev simulation · Success"),
                L("开发测试 · 取消", "Dev simulation · Cancelled"),
                L("开发测试 · 失败", "Dev simulation · Failed"),
                L("开发测试 · 待处理订单", "Dev simulation · Pending order"),
                L("开发测试 · 重复回调", "Dev simulation · Replay callback")
            };
            int selection = !store.DeveloperMode ? 0 : store.DeveloperReplay ? 5 : store.DeveloperOutcome switch
            {
                StoreResult.Cancelled => 2, StoreResult.Failed => 3, StoreResult.Pending => 4, _ => 1
            };
            dropdown.SetValueWithoutNotify(dropdown.choices[selection]);
            dropdown.RegisterValueChangedCallback(evt =>
            {
                int index = dropdown.choices.IndexOf(evt.newValue);
                if (index == 0) store.DisableDeveloperSimulation();
                else if (index > 0) store.UseDeveloperSimulation(index switch
                {
                    2 => StoreResult.Cancelled, 3 => StoreResult.Failed, 4 => StoreResult.Pending,
                    _ => StoreResult.Success
                }, duplicate: index == 5);
            });
#else
            dropdown.RemoveFromHierarchy();
#endif
        }

        private void Render()
        {
            renderedDay = DateTime.UtcNow.Date;
            var offset = content.scrollOffset;
            content.Clear();
            root.Q<Label>("StoreGold").text = L("金币 ", "Gold ") + wallet.Gold;
            for (int i = 0; i < tabs.Length; i++) tabs[i].EnableInClassList("store-selected", i == page);
            if (page == 0) RenderProducts();
            else if (page == 1) RenderEvents();
            else RenderAds();
            content.scrollOffset = offset;
        }

        private void RenderProducts()
        {
            foreach (var product in store.Catalog.products)
            {
                if (!product.enabled) continue;
                var state = store.ProductState(product);
                var quote = store.Quote(product);
                string price = string.IsNullOrEmpty(quote.LocalizedPrice)
                    ? product.ReferencePrice + L(" · 参考价", " · Reference") : quote.LocalizedPrice;
                var item = Card(product.id, L(product.name, product.englishName), price, product.image);
                AddText(item, ProductStatus(state), "store-state");
                var actions = Actions(item);
                AddAction(actions, "StoreDetails_" + product.id, L("详情", "Details"), () =>
                {
                    expanded = expanded == product.id ? null : product.id;
                    Render();
                });
                bool pending = store.IsPending(product);
                var buy = AddAction(actions, "StoreBuy_" + product.id, pending ? L("检查订单", "Check order") :
                    state == StoreProductState.Failed ? L("重试", "Retry") : L("购买", "Buy"),
                    () => Run(pending ? store.RestoreAsync() : store.PurchaseAsync(product.id)), true);
                buy.SetEnabled((pending && store.CanRestore && !store.ShoppingBusy) ||
                    state is StoreProductState.Available or StoreProductState.Failed);
                if (expanded == product.id)
                {
                    AddText(item, L(product.description, product.englishDescription), "store-body");
                    AddText(item, product.once ? L("每个账号一次", "Once per account") :
                        L("可重复购买", "Repeatable"), "store-state");
                }
            }
        }

        private void RenderEvents()
        {
            var checkIn = Card("StoreCheckIn", L("七日签到", "Seven-day Check-in"),
                L("按 UTC 日期领取 · 断签保留进度", "One claim per UTC day · Progress is kept"), null);
            for (int i = 0; i < store.Catalog.checkIn.Length; i++)
            {
                var status = store.CheckInState(i);
                var reward = store.Catalog.checkIn[i];
                string text = RewardText(reward);
                AddText(checkIn, $"{i + 1} · {text} · {RewardStatus(status)}", "store-body");
            }
            var claim = AddAction(Actions(checkIn), "StoreClaimCheckIn", L("领取签到", "Claim check-in"),
                () => Report(store.ClaimCheckIn()), true);
            claim.SetEnabled(store.CheckInState(store.CheckInDays) == StoreRewardState.Claimable);

            var active = store.Catalog.events.Where(store.IsEventActive).ToArray();
            if (active.Length == 0) AddText(content, L("暂无进行中的限时活动", "No limited-time events right now."), "store-empty", "StoreEventsEmpty");
            foreach (var activity in active)
            {
                var item = Card(activity.id, L(activity.name, activity.englishName),
                    L(activity.description, activity.englishDescription), activity.image);
                var state = store.EventState(activity);
                AddText(item, RewardText(activity.reward) + " · " + RewardStatus(state), "store-state");
                var eventClaim = AddAction(Actions(item), "StoreClaim_" + activity.id,
                    L("领取", "Claim"), () => Report(store.ClaimEvent(activity.id)), true);
                eventClaim.SetEnabled(state == StoreRewardState.Claimable);
            }
        }

        private void RenderAds()
        {
            var item = Card("StoreFreeGold", L("激励广告金币", "Rewarded Gold"),
                L($"完整观看奖励 {store.Catalog.storeAdGold} 金币 · 今日剩余 {store.FreeAdsRemaining} 次",
                    $"Earn {store.Catalog.storeAdGold} gold per full view · {store.FreeAdsRemaining} remaining today"),
                "UI/Toolkit/CardShop/Layers/Coin");
            var state = store.WatchingAd ? StoreRewardState.Locked : store.CanWatchFreeGold ? StoreRewardState.Claimable :
                store.FreeAdsRemaining == 0 ? StoreRewardState.Claimed : StoreRewardState.Unavailable;
            AddText(item, RewardStatus(state), "store-state");
            AddAction(Actions(item), "StoreWatchAd", L("观看", "Watch"),
                () => Run(store.WatchFreeGoldAsync()), true).SetEnabled(state == StoreRewardState.Claimable);
        }

        private VisualElement Card(string name, string title, string subtitle, string path)
        {
            var item = new VisualElement { name = name };
            item.AddToClassList("store-item");
            var row = new VisualElement();
            row.AddToClassList("store-item-row");
            if (!string.IsNullOrEmpty(path) && Resources.Load<Texture2D>(path) is Texture2D texture)
            {
                var art = new VisualElement();
                art.AddToClassList("store-item-art");
                art.style.backgroundImage = new StyleBackground(texture);
                row.Add(art);
            }
            var text = new VisualElement();
            text.AddToClassList("store-item-text");
            AddText(text, title, "store-item-title");
            AddText(text, subtitle, "store-body");
            row.Add(text);
            item.Add(row);
            content.Add(item);
            return item;
        }

        private static void AddText(VisualElement parent, string text, string style, string name = null)
        {
            var label = new Label(text) { name = name };
            label.AddToClassList(style);
            parent.Add(label);
        }

        private static VisualElement Actions(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("store-actions");
            parent.Add(row);
            return row;
        }

        private static Button AddAction(VisualElement row, string name, string text, Action click, bool primary = false)
        {
            var button = new Button(click) { name = name, text = text };
            button.AddToClassList("store-button");
            if (primary) button.AddToClassList("store-primary");
            row.Add(button);
            return button;
        }

        private async void Run(Task<StoreResult> task)
        {
            if (!task.IsCompleted) root.Q<Label>("StoreFeedback").text = L("处理中…", "Processing…");
            var result = await task;
            if (root.panel != null) Report(result);
        }

        private void Report(StoreResult result) => root.Q<Label>("StoreFeedback").text = ResultMessage(result);

        internal static string ResultMessage(StoreResult result) => result switch
        {
            StoreResult.Success => L("已发放", "Reward granted"),
            StoreResult.Cancelled => L("已取消", "Cancelled"),
            StoreResult.Pending => L("等待订单确认", "Awaiting order confirmation"),
            StoreResult.Duplicate => L("已领取或已处理", "Already processed"),
            StoreResult.Unavailable => L("服务暂未开放", "Service unavailable"),
            StoreResult.Locked => L("当前不可领取", "Not claimable"),
            StoreResult.NothingToRestore => L("没有可恢复的购买", "Nothing to restore"),
            _ => L("操作失败，请重试", "Operation failed. Try again.")
        };

        private static string ProductStatus(StoreProductState state) => state switch
        {
            StoreProductState.Available => L("可购买", "Available"),
            StoreProductState.Purchasing => L("处理中", "Processing"),
            StoreProductState.Purchased => L("已拥有", "Owned"),
            StoreProductState.Failed => L("购买失败", "Purchase failed"),
            _ => L("购买服务暂未开放", "Purchase service unavailable")
        };

        private static string RewardText(StoreReward reward) =>
            string.IsNullOrEmpty(reward.label) ? L($"{reward.gold} 金币", $"{reward.gold} gold")
                : L(reward.label, reward.englishLabel ?? reward.label);

        private static string RewardStatus(StoreRewardState state) => state switch
        {
            StoreRewardState.Claimable => L("可领取", "Claimable"),
            StoreRewardState.Claimed => L("已领取", "Claimed"),
            StoreRewardState.Locked => L("未开放", "Locked"),
            _ => L("暂不可用", "Unavailable")
        };
    }
}
