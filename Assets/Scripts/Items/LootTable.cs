using UnityEngine;

namespace BloodAndGold.Items
{
    /// <summary>A weighted list of items (Create > Blood and Gold > Loot Table). Used by spawn points, chests and enemy drops.</summary>
    [CreateAssetMenu(menuName = "Blood and Gold/Loot Table", fileName = "LootTable")]
    public class LootTable : ScriptableObject
    {
        [System.Serializable]
        public class Entry
        {
            public ItemDefinition item;
            [Tooltip("Relative chance. 70 / 20 / 10 means 70%, 20% and 10%.")]
            [Min(0f)] public float weight = 1f;
            [Tooltip("0 = the item's default amount.")]
            [Min(0)] public int minAmount = 0;
            [Min(0)] public int maxAmount = 0;
        }

        public Entry[] entries;

        /// <summary>Picks one entry by weight. False if the table is empty.</summary>
        public bool Roll(out ItemDefinition item, out int amount)
        {
            item = null; amount = 0;
            if (entries == null) return false;
            float total = 0f;
            foreach (var e in entries) if (e != null && e.item != null) total += e.weight;
            if (total <= 0f) return false;

            float r = Random.value * total;
            Entry chosen = null;
            foreach (var e in entries)
            {
                if (e == null || e.item == null || e.weight <= 0f) continue;
                chosen = e;
                r -= e.weight;
                if (r <= 0f) break;
            }
            if (chosen == null) return false;
            item = chosen.item;
            int lo = chosen.minAmount, hi = Mathf.Max(chosen.minAmount, chosen.maxAmount);
            amount = lo <= 0 ? item.defaultAmount : Random.Range(lo, hi + 1);
            return true;
        }
    }
}
