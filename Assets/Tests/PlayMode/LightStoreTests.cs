using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace PinballRoguelite.Tests
{
    public sealed class LightStoreTests
    {
        private sealed class Clock : IStoreClock
        {
            public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        }

        private static string SavePath() => Path.Combine(Path.GetTempPath(), "store-" + Guid.NewGuid() + ".json");
        private static V4CardCollection Open(string path) => new(V4CardCatalog.Load(), path);

        private sealed class UnverifiedPlatform : IStorePaymentService
        {
            public StoreQuote Quote(StoreProduct product) => new(true, "Platform price");
            public Task<StoreOrder> PurchaseAsync(StoreProduct product, string accountId) =>
                Task.FromResult(new StoreOrder { status = StoreResult.Success, productId = product.id, orderReference = "unverified" });
            public Task<StoreOrder> QueryOrderAsync(string reference, string accountId) =>
                Task.FromResult(new StoreOrder { status = StoreResult.Unavailable });
            public Task<VerifiedStoreOrder> VerifyWithAuthorityAsync(StoreOrder order, string accountId) =>
                Task.FromResult<VerifiedStoreOrder>(null);
            public Task<IReadOnlyList<StoreOrder>> RestoreAsync(string accountId) =>
                Task.FromResult<IReadOnlyList<StoreOrder>>(Array.Empty<StoreOrder>());
        }

        [Test]
        public void ClientPurchaseSuccessCannotGrantWithoutVerifiedReward()
        {
            string path = SavePath();
            try
            {
                var wallet = Open(path);
                wallet.ConfigureStoreAdapters(new UnverifiedPlatform(), null);
                var product = wallet.Store.Catalog.FindProduct("starter_bundle_01");
                Assert.That(wallet.Store.Quote(product).LocalizedPrice, Is.EqualTo("Platform price"));
                Assert.That(wallet.Store.PurchaseAsync(product.id).Result, Is.EqualTo(StoreResult.Failed));
                Assert.That(wallet.Gold, Is.Zero);
                Assert.That(wallet.OwnsStoreProduct(product.id), Is.False);
                Assert.That(Open(path).Store.IsPending(product), Is.True);
            }
            finally { File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator PaymentsHandleBusyCancellationFailurePendingAndDuplicateReceipts()
        {
            string path = SavePath();
            try
            {
                var wallet = Open(path);
                var store = wallet.Store;
                const string starter = "starter_bundle_01", small = "gold_pack_small", premium = "marble_skin_premium";
                Assert.That(store.Catalog.products, Has.Length.EqualTo(6));
                Assert.That(store.Catalog.FindProduct(premium).ReferencePrice, Is.EqualTo("USD 2.99"));
                Assert.That(store.PurchaseAsync(starter).Result, Is.EqualTo(StoreResult.Unavailable));
                Assert.That(store.WatchFreeGoldAsync().Result, Is.EqualTo(StoreResult.Unavailable));

                foreach (var mode in new[] { StoreResult.Cancelled, StoreResult.Failed })
                {
                    store.UseDeveloperSimulation(mode);
                    var attempt = store.PurchaseAsync(starter);
                    Assert.That(store.ProductState(store.Catalog.FindProduct(starter)), Is.EqualTo(StoreProductState.Purchasing));
                    Assert.That(store.PurchaseAsync(starter).Result, Is.EqualTo(StoreResult.Pending));
                    yield return Until(attempt);
                    Assert.That(attempt.Result, Is.EqualTo(mode));
                    Assert.That(wallet.Gold, Is.Zero);
                }

                store.UseDeveloperSimulation(StoreResult.Pending);
                var pending = store.PurchaseAsync(small);
                yield return Until(pending);
                Assert.That(pending.Result, Is.EqualTo(StoreResult.Pending));
                Assert.That(wallet.Gold, Is.Zero);
                wallet = Open(path);
                store = wallet.Store;
                Assert.That(store.IsPending(store.Catalog.FindProduct(small)), Is.True);
                store.UseDeveloperSimulation(StoreResult.Success);
                var reconcile = store.RestoreAsync();
                yield return Until(reconcile);
                Assert.That(reconcile.Result, Is.EqualTo(StoreResult.Success));
                Assert.That(wallet.Gold, Is.EqualTo(200));

                foreach (var id in new[] { starter, premium })
                {
                    var paid = store.PurchaseAsync(id);
                    yield return Until(paid);
                    Assert.That(paid.Result, Is.EqualTo(StoreResult.Success));
                    Assert.That(store.ProductState(store.Catalog.FindProduct(id)), Is.EqualTo(StoreProductState.Purchased));
                    Assert.That(store.PurchaseAsync(id).Result, Is.EqualTo(StoreResult.Unavailable));
                }
                var restore = store.RestoreAsync();
                yield return Until(restore);
                Assert.That(restore.Result, Is.EqualTo(StoreResult.NothingToRestore));
                Assert.That(wallet.Gold, Is.EqualTo(400));
                store.UseDeveloperSimulation(StoreResult.Success, duplicate: true);
                var purchase = store.PurchaseAsync(small);
                yield return Until(purchase);
                Assert.That(purchase.Result, Is.EqualTo(StoreResult.Success));
                purchase = store.PurchaseAsync(small);
                yield return Until(purchase);
                Assert.That(purchase.Result, Is.EqualTo(StoreResult.Duplicate));
                wallet = Open(path);
                Assert.That(wallet.Gold, Is.EqualTo(600));
                Assert.That(wallet.OwnsStoreProduct(starter), Is.True);
                Assert.That(wallet.OwnsStoreCosmetic("marble:premium"), Is.True);
                Assert.That(wallet.OwnsStoreCosmetic("trail:premium"), Is.True);
                Assert.That(wallet.OwnsStoreCosmetic("marble:starter"), Is.True);
                Assert.That(wallet.Store.IsPending(wallet.Store.Catalog.FindProduct(small)), Is.False);
            }
            finally { File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator SignInEventsAndAdsShareWalletAndNeverRepeatClaims()
        {
            string path = SavePath();
            try
            {
                File.WriteAllText(path, "{\"gold\":120,\"purchased\":[\"CARD_01\"],\"clearedTerritories\":[\"demon-castle\"]}");
                var wallet = Open(path);
                Assert.That(wallet.DebugAwardGrowthXp(35), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("SKILL_01"), Is.True);
                var clock = new Clock();
                var store = new StoreRuntime(wallet, clock: clock);
                Assert.That(store.Catalog.events.Any(store.IsEventActive), Is.False);
                Assert.That(store.CheckInState(1), Is.EqualTo(StoreRewardState.Locked));
                for (int i = 0; i < 7; i++)
                {
                    Assert.That(store.ClaimCheckIn(), Is.EqualTo(StoreResult.Success));
                    Assert.That(store.ClaimCheckIn(), Is.EqualTo(StoreResult.Locked));
                    clock.UtcNow = clock.UtcNow.AddDays(i == 2 ? 4 : 1);
                }
                Assert.That(store.CheckInDays, Is.EqualTo(7));
                Assert.That(store.ClaimCheckIn(), Is.EqualTo(StoreResult.Locked));
                Assert.That(wallet.OwnsStoreCosmetic("frame:checkin_gold"), Is.True);
                Assert.That(typeof(V4CardCollection).GetMethod("TryUpdateProfile", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(wallet, new object[] { "Store tester", "ghost", "checkin_gold", "hidden" }), Is.True);
                string uid = wallet.Profile.ProfileId;
                Assert.That(wallet.Gold, Is.EqualTo(320));
                Assert.That(store.WatchFreeGoldAsync().Result, Is.EqualTo(StoreResult.Unavailable));

                store.UseDeveloperSimulation(StoreResult.Success, duplicate: true);
                Assert.That(store.ClaimEvent("developer_event_01"), Is.EqualTo(StoreResult.Success));
                Assert.That(store.ClaimEvent("developer_event_01"), Is.EqualTo(StoreResult.Locked));
                var watch = store.WatchFreeGoldAsync();
                yield return Until(watch);
                Assert.That(watch.Result, Is.EqualTo(StoreResult.Success));
                watch = store.WatchFreeGoldAsync();
                yield return Until(watch);
                Assert.That(watch.Result, Is.EqualTo(StoreResult.Duplicate));
                store.UseDeveloperSimulation(StoreResult.Success);
                for (int i = 0; i < 2; i++)
                {
                    watch = store.WatchFreeGoldAsync();
                    yield return Until(watch);
                    Assert.That(watch.Result, Is.EqualTo(StoreResult.Success));
                }
                Assert.That(store.FreeAdsRemaining, Is.Zero);
                Assert.That(store.WatchFreeGoldAsync().Result, Is.EqualTo(StoreResult.Unavailable));
                wallet = Open(path);
                Assert.That(wallet.Gold, Is.EqualTo(420));
                Assert.That(new StoreRuntime(wallet, clock: clock).FreeAdsRemaining, Is.Zero);
                Assert.That(wallet.HasClearedTerritory("demon-castle"), Is.True);
                Assert.That(wallet.Profile.ProfileId, Is.EqualTo(uid));
                Assert.That(wallet.Profile.DisplayName, Is.EqualTo("Store tester"));
                Assert.That(wallet.Profile.SelectedAvatarFrameId, Is.EqualTo("checkin_gold"));
                Assert.That(wallet.GrowthRank("SKILL_01"), Is.EqualTo(1));
                Assert.That(wallet.IsUnlocked(wallet.Catalog.cards.First(card => card.id == "CARD_01")), Is.True);
            }
            finally { File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator HomeStoreTabsAndSafeAreaWorkAndReturnToSameChapter()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null;
            var game = Object.FindFirstObjectByType<GameRoot>();
            var panelSettings = game.CurrentScreen.GetComponent<UIDocument>().panelSettings;
            string path = SavePath();
            var wallet = Open(path);
            Assert.That(wallet.Credit(47), Is.True);
            try
            {
                foreach (var size in new[] { new Vector2Int(750, 1334), new Vector2Int(780, 1688), new Vector2Int(420, 1280) })
                {
                    var host = new GameObject("StoreViewportTest");
                    var target = new RenderTexture(size.x, size.y, 24);
                    Assert.That(target.Create(), Is.True);
                    var panel = Object.Instantiate(panelSettings);
                    panel.targetTexture = target;
                    try
                    {
                        host.AddComponent<HomeScreenController>().Setup(panel, wallet, BattleProgression.Load(), _ => false, null, null);
                        var tree = host.GetComponent<UIDocument>().rootVisualElement;
                        yield return null;
                        yield return null;
                        Click(tree, "Home_Button_ChapterNext");
                        string chapter = tree.Q<Label>("HomeChapterName").text;
                        var entry = tree.Q<Button>("Home_Button_MonetizationStore");
                        Assert.That(tree.panel.Pick(entry.worldBound.center), Is.SameAs(entry));
                        Click(tree, "Home_Button_MonetizationStore");
                        yield return null;
                        yield return null;
                        Assert.That(tree.Q<Label>("StoreGold").text, Does.Contain("47"));
                        Assert.That(tree.Q("starter_bundle_01"), Is.Not.Null);
                        Capture(target, size);
                        Click(tree, "StoreDetails_starter_bundle_01");
                        Assert.That(tree.Q("starter_bundle_01").Query<Label>().ToList()
                            .Any(label => label.text.Contains("USD 0.99")), Is.True);
                        var back = tree.Q<Button>("StoreBack");
                        Assert.That(tree.Q("StoreViewport").worldBound.Contains(back.worldBound.center), Is.True);
                        Assert.That(tree.panel.Pick(back.worldBound.center), Is.SameAs(back));
                        Click(tree, "StoreEventsTab");
                        Assert.That(tree.Q("StoreEventsEmpty"), Is.Not.Null);
                        Click(tree, "StoreRewardsTab");
                        Assert.That(tree.Q<Button>("StoreWatchAd").enabledInHierarchy, Is.False);
                        Click(tree, "StoreBack");
                        Assert.That(tree.Q("StoreViewport"), Is.Null);
                        Assert.That(tree.Q("Home_Button_CardShop"), Is.Not.Null);
                        Assert.That(tree.Q<Label>("HomeChapterName").text, Is.EqualTo(chapter));
                    }
                    finally
                    {
                        Object.Destroy(host);
                        Object.Destroy(panel);
                        Object.Destroy(target);
                    }
                    yield return null;
                }
            }
            finally { File.Delete(path); }
        }

        private static void Capture(RenderTexture target, Vector2Int size)
        {
            string directory = System.Environment.GetEnvironmentVariable("PINBALL_STORE_CAPTURE");
            if (string.IsNullOrEmpty(directory)) return;
            var previous = RenderTexture.active;
            var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(directory, $"Store-{size.x}x{size.y}.png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }

        [UnityTest]
        public IEnumerator BattleAdOnlyAppearsAfterSettlementAndPaysOnceAcrossReload()
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            string path = SavePath();
            float timeScale = Time.timeScale;
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var root = Object.FindFirstObjectByType<GameRoot>();
                var wallet = Open(path);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, wallet);
                root.ShowHome();
                wallet.Store.UseDeveloperSimulation(StoreResult.Success);
                yield return null;
                Click(root.CurrentScreen.GetComponent<UIDocument>().rootVisualElement, "Home_Button_Start");
                yield return null;
                var screen = (GameplayScreen)root.CurrentScreen;
                var ui = screen.GetComponentInChildren<V4BattleUIController>().GetComponent<UIDocument>().rootVisualElement;
                Assert.That(ui.Q("StoreBattleAd"), Is.Null);
                Assert.That(typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv)
                    .Invoke(screen, new object[] { V4PegKind.Explosion }), Is.True);
                var board = (V4PinballBoard)typeof(GameplayScreen).GetField("v4Board", priv).GetValue(screen);
                foreach (var monster in board.Monsters) monster.ApplyDamage(10000);
                yield return new WaitForSecondsRealtime(.45f);
                Assert.That(ui.Q<Button>("StoreBattleAd"), Is.Not.Null);
                int before = wallet.Gold;
                Click(ui, "StoreBattleAd");
                Assert.That(typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv)
                    .Invoke(screen, new object[] { V4PegKind.Burn }), Is.False);
                yield return new WaitForSecondsRealtime(.7f);
                Assert.That(wallet.Gold, Is.EqualTo(before + 7));
                Assert.That(ui.Q<Button>("StoreBattleAd").enabledInHierarchy, Is.False);
                var reloaded = Open(path);
                Assert.That(reloaded.Gold, Is.EqualTo(before + 7));
                reloaded.Store.UseDeveloperSimulation(StoreResult.Success);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, reloaded);
                root.ShowHome();
                yield return null;
                Click(root.CurrentScreen.GetComponent<UIDocument>().rootVisualElement, "Home_Button_Start");
                yield return null;
                ui = root.CurrentScreen.GetComponentInChildren<V4BattleUIController>().GetComponent<UIDocument>().rootVisualElement;
                Assert.That(ui.Q("StoreBattleAd"), Is.Null);
                Assert.That(reloaded.Gold, Is.EqualTo(before + 7));
            }
            finally
            {
                Time.timeScale = timeScale;
                File.Delete(path);
            }
        }

        private static IEnumerator Until(Task task)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(task.IsCompleted, Is.True);
            if (task.IsFaulted) throw task.Exception;
        }

        private static void Click(VisualElement root, string name)
        {
            var button = root.Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }
}
