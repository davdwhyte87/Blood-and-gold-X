using UnityEngine;
using BloodAndGold.Player;

namespace BloodAndGold.Items
{
    /// <summary>
    /// An item lying in the world. Created and recycled by PickupPool; animated by PickupAnimator.
    /// The root holds a trigger on the Pickup layer; the visual is a child that bobs and spins.
    /// </summary>
    public class WorldPickup : MonoBehaviour, IInteractable
    {
        public const float HoverHeight = 0.5f;

        public ItemDefinition Item { get; private set; }
        public int Amount { get; set; }
        /// <summary>Set while a gold magnet is pulling this pickup towards a player.</summary>
        public PickupCollector MagnetCollector { get; set; }
        /// <summary>Called once when the pickup is taken (spawn points use it to respawn).</summary>
        public event System.Action<WorldPickup> Collected;

        internal Transform Visual;
        internal ItemDefinition VisualItem;
        internal float Phase;

        public string InteractLabel => Item != null ? Item.displayName : string.Empty;
        public Vector3 Position => transform.position;
        public bool CanInteract => Item != null && Item.pickupMode == PickupMode.Tap && gameObject.activeInHierarchy;

        public void Interact(PickupCollector by)
        {
            if (by != null) by.TryCollect(this, true);
        }

        internal void Setup(ItemDefinition item, int amount)
        {
            Item = item;
            Amount = amount;
            MagnetCollector = null;
            Collected = null;
            Phase = Random.value * 6.28f;
        }

        /// <summary>Removes the pickup from the world and tells whoever spawned it.</summary>
        public void Consume()
        {
            var callback = Collected;
            Collected = null;
            MagnetCollector = null;
            PickupPool.Release(this);
            callback?.Invoke(this);
        }
    }
}
