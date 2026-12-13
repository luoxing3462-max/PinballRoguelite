using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace PinballRoguelite
{
    public enum StoreProductState { Available, Purchasing, Purchased, Unavailable, Failed }
    public enum StoreRewardState { Claimable, Claimed, Locked, Unavailable }
    public enum StoreResult { Success, Cancelled, Failed, Pending, Unavailable, Duplicate, Locked, NothingToRestore }
    public enum StoreAdPlacement { FreeGold, BattleVictory }

    public readonly struct StoreQuote
    {
        public readonly bool Available;
        public readonly string LocalizedPrice;
        public StoreQuote(bool available, string price) { Available = available; LocalizedPrice = price; }
    }

    public sealed class StoreOrder
    {
        public StoreResult status;
        public string productId, orderReference, receipt;
    }

    // Only the trusted validation adapter should construct a successful grant. The canonical
    // transaction ID comes from platform/backend verification, never from the UI or local save.
    public sealed class VerifiedStoreOrder
    {
        public string provider, transactionId, productId, accountId;
        public bool simulation;
        public StoreReward authorizedReward;
    }

    public interface IStorePaymentService
    {
        StoreQuote Quote(StoreProduct product);
        Task<StoreOrder> PurchaseAsync(StoreProduct product, string accountId);
        Task<StoreOrder> QueryOrderAsync(string orderReference, string accountId);
        Task<VerifiedStoreOrder> VerifyWithAuthorityAsync(StoreOrder order, string accountId);
        Task<IReadOnlyList<StoreOrder>> RestoreAsync(string accountId);
    }

    public readonly struct StoreAdResult
    {
        public readonly StoreResult Status;
        public readonly string ImpressionId;
        public StoreAdResult(StoreResult status, string impressionId = null)
        {
            Status = status;
            ImpressionId = impressionId;
        }
    }

    public interface IRewardedAdService
    {
        bool IsAvailable(StoreAdPlacement placement);
        Task<StoreAdResult> ShowAsync(StoreAdPlacement placement);
    }

    public interface IStoreClock { DateTimeOffset UtcNow { get; } }

    internal sealed class LocalStoreClock : IStoreClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    internal sealed class UnavailableStoreServices : IStorePaymentService, IRewardedAdService
    {
        internal static readonly UnavailableStoreServices Instance = new();
        public StoreQuote Quote(StoreProduct product) => default;
        public Task<StoreOrder> PurchaseAsync(StoreProduct product, string accountId) => QueryOrderAsync(null, accountId);
        public Task<StoreOrder> QueryOrderAsync(string orderReference, string accountId) =>
            Task.FromResult(new StoreOrder { status = StoreResult.Unavailable });
        public Task<VerifiedStoreOrder> VerifyWithAuthorityAsync(StoreOrder order, string accountId) =>
            Task.FromResult<VerifiedStoreOrder>(null);
        public Task<IReadOnlyList<StoreOrder>> RestoreAsync(string accountId) =>
            Task.FromResult<IReadOnlyList<StoreOrder>>(null);
        public bool IsAvailable(StoreAdPlacement placement) => false;
        public Task<StoreAdResult> ShowAsync(StoreAdPlacement placement) =>
            Task.FromResult(new StoreAdResult(StoreResult.Unavailable));
    }

    public sealed class StoreRuntime
    {
        private readonly V4CardCollection wallet;
        private readonly IStoreClock clock;
        private IStorePaymentService payments;
        private IRewardedAdService ads;
        private bool purchasing, watching;
        private string failedProduct;
        public event Action Changed;
        public StoreCatalog Catalog { get; }
        public int CheckInDays => wallet.StoreData.checkInDays;
        public bool ShoppingBusy => purchasing;
        public bool WatchingAd => watching;
        public bool DeveloperMode { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal StoreResult DeveloperOutcome { get; private set; }
        internal bool DeveloperReplay { get; private set; }
#endif

        public StoreRuntime(V4CardCollection wallet, StoreCatalog catalog = null, IStoreClock clock = null,
            IStorePaymentService payments = null, IRewardedAdService ads = null)
        {
            this.wallet = wallet;
            this.clock = clock ?? new LocalStoreClock();
            this.payments = payments ?? UnavailableStoreServices.Instance;
            this.ads = ads ?? UnavailableStoreServices.Instance;
            Catalog = catalog ?? StoreCatalog.Shared;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void UseDeveloperSimulation(StoreResult outcome, bool duplicate = false)
        {
            if (purchasing || watching) return;
            var mock = new MockStoreServices(Catalog, outcome, duplicate);
            DeveloperMode = true;
            DeveloperOutcome = outcome;
            DeveloperReplay = duplicate;
            payments = mock;
            ads = mock;
            Changed?.Invoke();
        }

        public void DisableDeveloperSimulation()
        {
            if (purchasing || watching) return;
            DeveloperMode = false;
            payments = UnavailableStoreServices.Instance;
            ads = UnavailableStoreServices.Instance;
            Changed?.Invoke();
        }
#endif

        private int Day => (int)(clock.UtcNow.UtcDateTime.Ticks / TimeSpan.TicksPerDay);
        public StoreQuote Quote(StoreProduct product)
        {
            var quote = payments.Quote(product);
            return new StoreQuote(quote.Available && !string.IsNullOrWhiteSpace(quote.LocalizedPrice), quote.LocalizedPrice);
        }
        public bool IsPending(StoreProduct product) =>
            Array.Exists(wallet.StoreData.pending, item => item.product == product.id);
        public StoreProductState ProductState(StoreProduct product)
        {
            if (product.once && wallet.OwnsStoreProduct(product.id)) return StoreProductState.Purchased;
            if (purchasing || IsPending(product)) return StoreProductState.Purchasing;
            if (!product.enabled || !Quote(product).Available) return StoreProductState.Unavailable;
            return failedProduct == product.id ? StoreProductState.Failed : StoreProductState.Available;
        }

        public StoreRewardState CheckInState(int index)
        {
            if (index < 0 || index >= Catalog.checkIn.Length) return StoreRewardState.Unavailable;
            if (index < CheckInDays) return StoreRewardState.Claimed;
            return index == CheckInDays && Day > wallet.StoreData.lastCheckInUtcDay
                ? StoreRewardState.Claimable : StoreRewardState.Locked;
        }

        public StoreResult ClaimCheckIn()
        {
            int index = CheckInDays;
            if (CheckInState(index) != StoreRewardState.Claimable) return StoreResult.Locked;
            int day = Day;
            return Publish(wallet.GrantStoreReward("check-in:" + index, "check-in", null,
                Catalog.checkIn[index], day, checkIn: true));
        }

        public bool IsEventActive(StoreEvent activity) => activity.IsActive(clock.UtcNow, DeveloperMode);
        public StoreRewardState EventState(StoreEvent activity) => !IsEventActive(activity) ? StoreRewardState.Unavailable :
            wallet.HasStoreClaim("event:" + activity.id) ? StoreRewardState.Claimed : StoreRewardState.Claimable;

        public StoreResult ClaimEvent(string eventId)
        {
            var item = Array.Find(Catalog.events, evt => evt.id == eventId);
            if (item == null || EventState(item) != StoreRewardState.Claimable) return StoreResult.Locked;
            return Publish(wallet.GrantStoreReward("event:" + item.id, "event", item.id, item.reward, Day));
        }

        public bool CanWatchFreeGold => Catalog.storeAdsEnabled && Catalog.storeAdGold > 0 &&
            !watching && ads.IsAvailable(StoreAdPlacement.FreeGold) && FreeAdsRemaining > 0 &&
            !Array.Exists(wallet.StoreData.claims, item => item.source == "free-ad" && item.utcDay > Day);
        public int FreeAdsRemaining => Math.Max(0, Catalog.storeAdsPerDay -
            Array.FindAll(wallet.StoreData.claims, item => item.source == "free-ad" && item.utcDay == Day).Length);

        internal bool CanWatchBattle(string battleId, int fixedGold) =>
            !string.IsNullOrEmpty(battleId) && Catalog.battleAdsEnabled && BattleBonus(fixedGold) > 0 &&
            !watching && ads.IsAvailable(StoreAdPlacement.BattleVictory) &&
            !wallet.HasStoreClaim("battle-ad:" + battleId);

        internal int BattleBonus(int fixedGold) => (int)Math.Min(int.MaxValue,
            (long)Math.Max(0, fixedGold) * Math.Max(0, Catalog.battleAdPercent) / 100);

        public Task<StoreResult> WatchFreeGoldAsync() => WatchAsync(StoreAdPlacement.FreeGold, null, 0);
        internal Task<StoreResult> WatchBattleAsync(string battleId, int fixedGold) =>
            WatchAsync(StoreAdPlacement.BattleVictory, battleId, fixedGold);

        private async Task<StoreResult> WatchAsync(StoreAdPlacement placement, string battleId, int fixedGold)
        {
            bool free = placement == StoreAdPlacement.FreeGold;
            if (!(free ? CanWatchFreeGold : CanWatchBattle(battleId, fixedGold))) return StoreResult.Unavailable;
            watching = true;
            Changed?.Invoke();
            try
            {
                var result = await ads.ShowAsync(placement);
                if (result.Status != StoreResult.Success) return result.Status;
                if (string.IsNullOrWhiteSpace(result.ImpressionId) || result.ImpressionId.Length > 160)
                    return StoreResult.Failed;
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
                if (result.ImpressionId.StartsWith("mock:", StringComparison.Ordinal)) return StoreResult.Failed;
#endif
                string impression = "ad-impression:" + result.ImpressionId;
                if (Array.Exists(wallet.StoreData.claims, item => item.reference == impression)) return StoreResult.Duplicate;
                if (free && (FreeAdsRemaining == 0 ||
                    Array.Exists(wallet.StoreData.claims, item => item.source == "free-ad" && item.utcDay > Day)))
                    return StoreResult.Locked;
                return wallet.GrantStoreReward(free ? impression : "battle-ad:" + battleId,
                    free ? "free-ad" : "battle-ad", impression,
                    new StoreReward { gold = free ? Catalog.storeAdGold : BattleBonus(fixedGold) }, Day);
            }
            catch (Exception error)
            {
                UnityEngine.Debug.LogWarning("[Store] Ad failed: " + error.GetType().Name);
                return StoreResult.Failed;
            }
            finally
            {
                watching = false;
                Changed?.Invoke();
            }
        }

        public Task<StoreResult> PurchaseAsync(string productId)
        {
            var product = Catalog.FindProduct(productId);
            if (product == null || !product.enabled || ProductState(product) == StoreProductState.Purchased ||
                IsPending(product) || !Quote(product).Available) return Task.FromResult(StoreResult.Unavailable);
            return RunPurchaseAsync(productId, async () => await ApplyOrderAsync(
                await payments.PurchaseAsync(product, wallet.Profile.ProfileId), productId));
        }

        // Platform callbacks arriving outside an active purchase can use this same validation path.
        // A Pending result asks the adapter to retain/redeliver the callback, or reconcile by query.
        public Task<StoreResult> ProcessPaymentCallbackAsync(StoreOrder order)
        {
            if (!CanRestore || Catalog.FindProduct(order?.productId) == null)
                return Task.FromResult(StoreResult.Unavailable);
            return RunPurchaseAsync(order.productId, () => ApplyOrderAsync(order, order.productId));
        }

        public bool CanRestore => payments != UnavailableStoreServices.Instance;
        public Task<StoreResult> RestoreAsync()
        {
            if (!CanRestore) return Task.FromResult(StoreResult.Unavailable);
            return RunPurchaseAsync(null, async () =>
            {
                StoreResult outcome = StoreResult.NothingToRestore;
                // Pending consumables are resolved by explicit order status, never by blindly
                // reissuing a bundle from the store's restore-purchases list.
                foreach (var pending in wallet.StoreData.pending)
                {
                    var order = await payments.QueryOrderAsync(pending.reference, wallet.Profile.ProfileId);
                    if (order?.status == StoreResult.Unavailable) continue;
                    outcome = Merge(outcome, await ApplyOrderAsync(order, pending.product, pending.reference));
                }
                var restored = await payments.RestoreAsync(wallet.Profile.ProfileId);
                if (restored != null)
                    foreach (var order in restored)
                    {
                        if (Catalog.FindProduct(order?.productId)?.once != true) continue;
                        outcome = Merge(outcome, await ApplyOrderAsync(order, order.productId));
                    }
                return outcome;
            });
        }

        private static StoreResult Merge(StoreResult previous, StoreResult next)
        {
            if (previous == StoreResult.Success || next == StoreResult.Success) return StoreResult.Success;
            if (next == StoreResult.Duplicate) return previous;
            return next;
        }

        private async Task<StoreResult> RunPurchaseAsync(string productId, Func<Task<StoreResult>> action)
        {
            if (purchasing) return StoreResult.Pending;
            if (!wallet.EnsurePlayerProfile()) return StoreResult.Failed;
            purchasing = true;
            failedProduct = null;
            Changed?.Invoke();
            try
            {
                var result = await action();
                if (result == StoreResult.Failed) failedProduct = productId;
                return result;
            }
            catch (Exception error)
            {
                failedProduct = productId;
                UnityEngine.Debug.LogWarning("[Store] Purchase failed: " + error.GetType().Name);
                return StoreResult.Failed;
            }
            finally
            {
                purchasing = false;
                Changed?.Invoke();
            }
        }

        private async Task<StoreResult> ApplyOrderAsync(StoreOrder order, string expectedProduct, string pendingReference = null)
        {
            if (order == null || (order.productId != null && order.productId != expectedProduct)) return StoreResult.Failed;
            if (order.status == StoreResult.Pending)
            {
                if (string.IsNullOrWhiteSpace(order.orderReference) || order.orderReference.Length > 160 ||
                    (pendingReference != null && order.orderReference != pendingReference)) return StoreResult.Failed;
                return wallet.SetStorePending(order.orderReference, expectedProduct, true)
                    ? StoreResult.Pending : StoreResult.Failed;
            }
            if (order.status != StoreResult.Success)
            {
                if (pendingReference != null && (order.status == StoreResult.Failed || order.status == StoreResult.Cancelled) &&
                    !wallet.SetStorePending(pendingReference, expectedProduct, false)) return StoreResult.Failed;
                return order.status;
            }
            string reference = pendingReference ?? order.orderReference;
            if (string.IsNullOrWhiteSpace(reference) || reference.Length > 160 ||
                !wallet.SetStorePending(reference, expectedProduct, true)) return StoreResult.Failed;
            var verified = await payments.VerifyWithAuthorityAsync(order, wallet.Profile.ProfileId);
            if (verified?.authorizedReward == null || verified.productId != expectedProduct || verified.accountId != wallet.Profile.ProfileId ||
                string.IsNullOrWhiteSpace(verified.provider) || verified.provider.Contains(":") ||
                string.IsNullOrWhiteSpace(verified.transactionId) || verified.transactionId.Length > 160) return StoreResult.Failed;
            if (verified.simulation || verified.provider == "mock")
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (!DeveloperMode || payments is not MockStoreServices) return StoreResult.Failed;
#else
                return StoreResult.Failed;
#endif
            }
            var product = Catalog.FindProduct(expectedProduct);
            if (product == null) return StoreResult.Failed;
            return wallet.GrantStoreReward("payment:" + verified.provider + ":" + verified.transactionId,
                "payment", product.id, verified.authorizedReward, Day, product.once ? product.id : null, pendingReference: reference);
        }

        private StoreResult Publish(StoreResult result)
        {
            if (result == StoreResult.Success) Changed?.Invoke();
            return result;
        }
    }
}
