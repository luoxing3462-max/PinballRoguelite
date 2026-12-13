using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class V4TalentNode
    {
        public string id, name, description, unit;
        public int maxRank, price, requiredUpgrades, requiredClearedLevel;
        public float perRank;
        public bool available, allowFuturePaidEarlyUnlock;
    }

    [Serializable]
    public sealed class V4TalentCatalog
    {
        public int[] basicPrices;
        public float priceGrowth;
        public V4TalentNode[] basics, stages;

        public int Price(V4TalentNode node, int rank)
        {
            if (node.price > 0) return node.price;
            if (rank < basicPrices.Length) return basicPrices[rank];
            double price = basicPrices[basicPrices.Length - 1] * Math.Pow(priceGrowth, rank - basicPrices.Length + 1);
            return (int)Math.Min(int.MaxValue, Math.Round(price, MidpointRounding.AwayFromZero));
        }

        public static V4TalentCatalog Load()
        {
            var source = Resources.Load<TextAsset>("Gameplay/V4TalentCatalog");
            var catalog = source == null ? null : JsonUtility.FromJson<V4TalentCatalog>(source.text);
            if (catalog?.basics?.Length != 5 || catalog.stages?.Length != 5 ||
                catalog.basicPrices == null || catalog.basicPrices.Length == 0 ||
                catalog.basicPrices.Any(price => price <= 0) || catalog.priceGrowth < 1 ||
                catalog.basics.Concat(catalog.stages).Any(node => node == null || string.IsNullOrEmpty(node.id) ||
                    node.maxRank < 1 || node.price < 0 || node.perRank < 0) ||
                catalog.basics.Concat(catalog.stages).Select(node => node.id).Distinct().Count() != 10)
                throw new InvalidDataException("Invalid V4 talent catalogue.");
            return catalog;
        }
    }
}
