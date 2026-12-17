using System.Collections.Generic;
using UnityEngine;
using BloodAndGold.Controls;
using BloodAndGold.Items;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Finds pickups and interactables around Jack ten times a second (one non-allocating sphere check).
    /// Auto items are handed to the Inventory; gold within the magnet radius flies in; the nearest
    /// tap item or chest becomes the PICK UP target (button, F key, gamepad B).
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public class PickupCollector : MonoBehaviour
    {
        [SerializeField] private float reach = 1.5f;
        [SerializeField] private float magnetRadius = 2.5f;
        [SerializeField] private float scanInterval = 0.1f;
        [Tooltip("Layers holding pickups and interact areas. Empty = the Pickup layer.")]
        [SerializeField] private LayerMask pickupMask;

        private Inventory inventory;
        private PlayerInputReader input;
        private readonly Collider[] hits = new Collider[48];
        private readonly HashSet<WorldPickup> inReach = new HashSet<WorldPickup>();
        private readonly HashSet<WorldPickup> warned = new HashSet<WorldPickup>();
        private readonly List<WorldPickup> stale = new List<WorldPickup>();
        private float nextScan;

        public Inventory Inventory => inventory;
        /// <summary>What the PICK UP button acts on (null = hide the button).</summary>
        public IInteractable Target { get; private set; }
        public event System.Action<IInteractable> TargetChanged;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            input = GetComponent<PlayerInputReader>();
            if (pickupMask.value == 0) pickupMask = 1 << PickupPool.Layer;
        }

        private void Update()
        {
            if (input != null && input.InteractPressed && Target != null && Target.CanInteract)
            {
                Target.Interact(this);
                nextScan = 0f; // refresh the target right away
            }
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + scanInterval;
                Scan();
            }
        }

        private void Scan()
        {
            Vector3 me = transform.position;
            int n = Physics.OverlapSphereNonAlloc(me + Vector3.up * 0.9f, magnetRadius + 0.5f, hits, pickupMask, QueryTriggerInteraction.Collide);

            IInteractable best = null;
            float bestDist = float.MaxValue;
            inReach.Clear();

            for (int i = 0; i < n; i++)
            {
                var col = hits[i];
                if (col == null) continue;
                var it = col.GetComponentInParent<IInteractable>();
                if (it == null) continue;
                Vector3 d = it.Position - me; d.y = 0f;
                float dist = d.magnitude;

                if (it is WorldPickup p)
                {
                    if (p.Item == null || !p.gameObject.activeInHierarchy) continue;
                    if (p.Item.pickupMode == PickupMode.Tap)
                    {
                        if (dist <= reach && dist < bestDist) { best = p; bestDist = dist; }
                        continue;
                    }
                    if (dist <= reach)
                    {
                        inReach.Add(p);
                        TryCollect(p, false);
                    }
                    else if (p.Item.pickupMode == PickupMode.AutoMagnet && dist <= magnetRadius && p.MagnetCollector == null && inventory.CanAccept(p.Item))
                    {
                        p.MagnetCollector = this;
                    }
                }
                else if (it.CanInteract && dist <= reach && dist < bestDist)
                {
                    best = it; bestDist = dist;
                }
            }

            // Forget "bag full" warnings for items Jack has walked away from, so walking back warns again.
            stale.Clear();
            foreach (var w in warned) if (!inReach.Contains(w)) stale.Add(w);
            foreach (var w in stale) warned.Remove(w);

            if (!ReferenceEquals(best, Target))
            {
                Target = best;
                TargetChanged?.Invoke(best);
            }
        }

        /// <summary>Hands a pickup to the inventory. True if any of it was taken.</summary>
        public bool TryCollect(WorldPickup p, bool fromTap)
        {
            if (p == null || p.Item == null || !p.gameObject.activeInHierarchy) return false;
            int taken = inventory.TryAdd(p.Item, p.Amount, transform.position, out string reason);

            bool all = p.Item.type == ItemType.Weapon || taken >= p.Amount;
            if (all && (taken > 0 || p.Item.type == ItemType.Weapon))
            {
                warned.Remove(p);
                p.Consume();
                return true;
            }
            if (taken > 0) { p.Amount -= taken; return true; }

            if (reason != null && (fromTap || warned.Add(p))) inventory.RaiseMessage(reason);
            return false;
        }
    }
}
