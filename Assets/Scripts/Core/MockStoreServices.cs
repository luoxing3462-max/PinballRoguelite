#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PinballRoguelite
{
    internal sealed class MockStoreServices : IStorePaymentService, IRewardedAdService
    {
        private readonly StoreCatalog catalog;
        private readonly StoreResult outcome;
        private readonly bool duplicate;
        private readonly List<StoreOrder> restorable = new();
        private StoreOrder lastPurchase;
        private string lastAd;

        internal MockStoreServices(StoreCatalog catalog, StoreResult outcome, bool duplicate)
        {
            this.catalog = catalog;
            this.outcome = outcome;
            this.duplicate = duplicate;
        }

        public StoreQuote Quote(StoreProduct product) => new(product.enabled, "TEST · " + product.ReferencePrice);

        public async Task<StoreOrder> PurchaseAsync(StoreProduct product, string accountId)
        {
            await Task.Delay(450);
            if (duplicate && lastPurchase?.productId == product.id) return lastPurchase;
            string reference = "mock:" + product.id + ":" + Guid.NewGuid().ToString("N");
            var order = new StoreOrder
                { status = outcome, productId = product.id, orderReference = reference, receipt = reference };
            if (outcome == StoreResult.Success)
            {
                lastPurchase = order;
                if (product.once) restorable.Add(order);
            }
            return order;
        }

        public Task<StoreOrder> QueryOrderAsync(string orderReference, string accountId)
        {
            var pieces = orderReference?.Split(':');
            bool isMock = pieces?.Length == 3 && pieces[0] == "mock";
            return Task.FromResult(new StoreOrder
            {
                status = isMock ? outcome : StoreResult.Unavailable,
                productId = isMock ? pieces[1] : null,
                orderReference = orderReference,
                receipt = isMock ? orderReference : null
            });
        }

        public Task<VerifiedStoreOrder> VerifyWithAuthorityAsync(StoreOrder order, string accountId) =>
            Task.FromResult(order.receipt?.StartsWith("mock:", StringComparison.Ordinal) == true
                ? new VerifiedStoreOrder
                {
                    provider = "mock", transactionId = order.receipt, productId = order.productId,
                    accountId = accountId, simulation = true,
                    authorizedReward = catalog.FindProduct(order.productId)?.reward
                } : null);

        public Task<IReadOnlyList<StoreOrder>> RestoreAsync(string accountId) =>
            Task.FromResult<IReadOnlyList<StoreOrder>>(restorable.ToArray());

        public bool IsAvailable(StoreAdPlacement placement) => outcome != StoreResult.Unavailable;
        public async Task<StoreAdResult> ShowAsync(StoreAdPlacement placement)
        {
            await Task.Delay(450);
            if (outcome != StoreResult.Success)
                return new StoreAdResult(outcome == StoreResult.Pending ? StoreResult.Failed : outcome);
            if (!duplicate || lastAd == null) lastAd = "mock:" + Guid.NewGuid().ToString("N");
            return new StoreAdResult(StoreResult.Success, lastAd);
        }
    }
}
#endif
