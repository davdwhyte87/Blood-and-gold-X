using UnityEngine;

namespace BloodAndGold.Items
{
    /// <summary>
    /// Put on an enemy and call DropLoot() when it dies: rolls the loot table and drops items around it.
    /// Ready for the enemy phase; nothing calls it yet.
    /// </summary>
    public class EnemyLootDropper : MonoBehaviour
    {
        public LootTable lootTable;
        [Range(0f, 1f)] public float dropChance = 1f;
        [Min(1)] public int rolls = 1;
        public float scatterRadius = 0.8f;

        public void DropLoot()
        {
            if (lootTable == null || Random.value > dropChance) return;
            for (int i = 0; i < rolls; i++)
            {
                if (!lootTable.Roll(out var item, out int amount)) continue;
                Vector2 c = Random.insideUnitCircle * scatterRadius;
                PickupPool.Spawn(item, amount, transform.position + new Vector3(c.x, 0f, c.y));
            }
        }
    }
}
