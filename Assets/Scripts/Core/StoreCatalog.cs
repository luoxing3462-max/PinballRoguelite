using System;
using System.Globalization;
using UnityEngine;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class StoreReward
    {
        public int gold;
        public string[] cosmetics;
        public string label, englishLabel;
    }

    [Serializable]
    public sealed class StoreProduct
    {
        public string id, name, englishName, description, englishDescription, image;
        public int referenceUsdCents;
        public bool enabled, once;
        public StoreReward reward;
        public string ReferencePrice => "USD " + (referenceUsdCents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
    }

    [Serializable]
    public sealed class StoreEvent
    {
        public string id, name, englishName, description, englishDescription, image, startsUtc, endsUtc;
        public bool enabled, developmentOnly;
        public StoreReward reward;

        public bool IsActive(DateTimeOffset now, bool development)
        {
            const DateTimeStyles utc = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
            return enabled && (!developmentOnly || development) &&
                DateTimeOffset.TryParse(startsUtc, CultureInfo.InvariantCulture, utc, out var start) &&
                DateTimeOffset.TryParse(endsUtc, CultureInfo.InvariantCulture, utc, out var end) &&
                now >= start && now < end;
        }
    }

    [Serializable]
    public sealed class StoreAppearance
    {
        public string id, image, trailResource, launcherResource, collisionEffectResource;
    }

    [Serializable]
    public sealed class StoreCatalog
    {
        public bool homeEntryEnabled, storeAdsEnabled, battleAdsEnabled;
        public int storeAdGold, storeAdsPerDay, battleAdPercent;
        public StoreProduct[] products;
        public StoreEvent[] events;
        public StoreReward[] checkIn;
        public StoreAppearance[] appearances;

        private static StoreCatalog shared;
        public static StoreCatalog Shared => shared ??= Load();
        public StoreProduct FindProduct(string id) => Array.Find(products, item => item.id == id);
        public StoreAppearance FindAppearance(string id) => Array.Find(appearances, item => item.id == id);

        private static StoreCatalog Load()
        {
            var asset = Resources.Load<TextAsset>("UI/Toolkit/Store/StoreCatalog");
            var data = asset == null ? null : JsonUtility.FromJson<StoreCatalog>(asset.text);
            if (data?.products == null || data.checkIn?.Length != 7 || data.events == null ||
                data.appearances == null) throw new InvalidOperationException("Store catalog is incomplete.");
            return data;
        }
    }

    [Serializable]
    internal sealed class StoreRecord
    {
        public string key, source, reference;
        public int utcDay;
    }

    [Serializable]
    internal sealed class StorePendingOrder
    {
        public string reference, product;
    }

    [Serializable]
    internal sealed class StoreSave
    {
        public string[] cosmetics = Array.Empty<string>();
        public string[] purchased = Array.Empty<string>();
        public StoreRecord[] claims = Array.Empty<StoreRecord>();
        public StorePendingOrder[] pending = Array.Empty<StorePendingOrder>();
        public int lastCheckInUtcDay = -1, checkInDays;
    }
}
