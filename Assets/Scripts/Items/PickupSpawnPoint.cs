using UnityEngine;

namespace BloodAndGold.Items
{
    /// <summary>
    /// Places a pickup in the level and puts it back a while after it is taken.
    /// Give it an Item (fixed) or a Loot Table (rolled each time).
    /// </summary>
    public class PickupSpawnPoint : MonoBehaviour
    {
        public ItemDefinition item;
        [Tooltip("0 = the item's default amount.")]
        [Min(0)] public int amount = 0;
        [Tooltip("If set, rolled on every spawn instead of using Item.")]
        public LootTable lootTable;
        [Tooltip("Seconds until it comes back after being taken. 0 = never.")]
        [Min(0f)] public float respawnSeconds = 60f;
        [SerializeField] private bool spawnOnStart = true;

        private WorldPickup current;

        private void Start()
        {
            if (spawnOnStart) Spawn();
        }

        public void Spawn()
        {
            if (current != null) return;
            ItemDefinition d = item;
            int a = amount;
            if (lootTable != null && lootTable.Roll(out var rolled, out int rolledAmount)) { d = rolled; a = rolledAmount; }
            if (d == null) return;
            if (a <= 0) a = d.defaultAmount;
            current = PickupPool.Spawn(d, a, transform.position);
            if (current != null) current.Collected += OnCollected;
        }

        private void OnCollected(WorldPickup p)
        {
            current = null;
            if (respawnSeconds > 0f && isActiveAndEnabled) Invoke(nameof(Spawn), respawnSeconds);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = item != null ? item.placeholderColor : new Color(1f, 0.8f, 0.2f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * WorldPickup.HoverHeight, 0.3f);
        }
    }
}
