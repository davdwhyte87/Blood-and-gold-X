using System.Collections.Generic;
using UnityEngine;
using BloodAndGold.Items;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Everything Jack carries: gold, ammo per type, health kits and two weapon slots.
    /// The one place that decides what can be taken (the "taken when" rules).
    /// Raises events instead of being polled: Changed, PickedUp and Message (for toasts).
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        [System.Serializable]
        public class WeaponSlot
        {
            public ItemDefinition weapon;
            public int loaded;
            public bool IsEmpty => weapon == null;
        }

        public const int SlotCount = 2;
        private const string GoldKey = "BloodAndGold.Gold";

        [Tooltip("Keep gold between play sessions (saved on the device).")]
        [SerializeField] private bool saveGold = true;
        [Tooltip("Used until a health kit has been picked up.")]
        [SerializeField] private int defaultHealthKitMax = 5;

        private readonly Dictionary<AmmoType, int> ammo = new Dictionary<AmmoType, int>();
        private readonly Dictionary<AmmoType, int> ammoMax = new Dictionary<AmmoType, int>();

        public int Gold { get; private set; }
        public int HealthKits { get; private set; }
        public int HealthKitMax { get; private set; }
        /// <summary>The kit type last picked up (how much and how fast it heals).</summary>
        public ItemDefinition HealthKitItem { get; private set; }
        public WeaponSlot[] Slots { get; } = { new WeaponSlot(), new WeaponSlot() };
        public int ActiveSlot { get; private set; }
        public WeaponSlot ActiveWeapon => Slots[ActiveSlot].IsEmpty ? null : Slots[ActiveSlot];

        public event System.Action Changed;
        public event System.Action<ItemDefinition, int> PickedUp;
        public event System.Action<string> Message;

        private void Awake()
        {
            HealthKitMax = defaultHealthKitMax;
            if (saveGold) Gold = PlayerPrefs.GetInt(GoldKey, 0);
        }

        public int Ammo(AmmoType type) => ammo.TryGetValue(type, out int v) ? v : 0;
        public int AmmoMax(AmmoType type) => ammoMax.TryGetValue(type, out int v) ? v : 0;

        public bool UsesAmmo(AmmoType type)
        {
            if (type == AmmoType.None) return false;
            foreach (var s in Slots) if (!s.IsEmpty && s.weapon.ammoType == type) return true;
            return false;
        }

        /// <summary>Would TryAdd take at least some of this item right now?</summary>
        public bool CanAccept(ItemDefinition item)
        {
            if (item == null) return false;
            switch (item.type)
            {
                case ItemType.Gold: return true;
                case ItemType.Ammo: return UsesAmmo(item.ammoType) && Ammo(item.ammoType) < Cap(item, 999);
                case ItemType.HealthKit: return HealthKits < Cap(item, defaultHealthKitMax);
                case ItemType.Weapon: return true;
            }
            return false;
        }

        /// <summary>
        /// Takes as much of the item as the rules allow and returns how much was taken.
        /// reason is a short player-facing line when nothing could be taken (or null to stay quiet).
        /// </summary>
        public int TryAdd(ItemDefinition item, int amount, Vector3 dropPosition, out string reason)
        {
            reason = null;
            if (item == null) return 0;
            if (item.type != ItemType.Weapon && amount <= 0) return 0;

            switch (item.type)
            {
                case ItemType.Gold:
                    Gold += amount;
                    if (saveGold) PlayerPrefs.SetInt(GoldKey, Gold);
                    Took(item, amount);
                    return amount;

                case ItemType.Ammo:
                {
                    if (!UsesAmmo(item.ammoType)) return 0; // no gun for it yet: leave it quietly
                    int cap = Cap(item, 999);
                    ammoMax[item.ammoType] = cap;
                    int room = cap - Ammo(item.ammoType);
                    if (room <= 0) { reason = item.displayName + " full"; return 0; }
                    int take = Mathf.Min(room, amount);
                    ammo[item.ammoType] = Ammo(item.ammoType) + take;
                    Took(item, take);
                    return take;
                }

                case ItemType.HealthKit:
                {
                    int cap = Cap(item, defaultHealthKitMax);
                    HealthKitMax = cap;
                    int room = cap - HealthKits;
                    if (room <= 0) { reason = "Bag full"; return 0; }
                    int take = Mathf.Min(room, amount);
                    HealthKits += take;
                    HealthKitItem = item;
                    Took(item, take);
                    return take;
                }

                case ItemType.Weapon:
                    AddWeapon(item, amount, dropPosition);
                    return amount;
            }
            return 0;
        }

        private void AddWeapon(ItemDefinition weapon, int loaded, Vector3 dropPosition)
        {
            int slot = Slots[0].IsEmpty ? 0 : Slots[1].IsEmpty ? 1 : ActiveSlot;
            var old = Slots[slot];
            if (!old.IsEmpty)
            {
                PickupPool.Spawn(old.weapon, old.loaded, DropPoint(dropPosition, 0));
                Message?.Invoke("Dropped " + old.weapon.displayName);
            }
            Slots[slot] = new WeaponSlot { weapon = weapon, loaded = Mathf.Clamp(loaded, 0, weapon.magazineSize) };
            ActiveSlot = slot;
            Took(weapon, 1);
        }

        public bool UseHealthKit()
        {
            if (HealthKits <= 0) return false;
            HealthKits--;
            Changed?.Invoke();
            return true;
        }

        public void SelectSlot(int index)
        {
            if (index < 0 || index >= SlotCount || Slots[index].IsEmpty || index == ActiveSlot) return;
            ActiveSlot = index;
            Changed?.Invoke();
        }

        public void CycleWeapon() => SelectSlot(ActiveSlot == 0 ? 1 : 0);

        /// <summary>Takes one round from the active weapon's magazine.</summary>
        public bool UseRound()
        {
            var w = ActiveWeapon;
            if (w == null || w.loaded <= 0) return false;
            w.loaded--;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Fills the active magazine from the spare ammo. Returns rounds moved.</summary>
        public int ReloadActive()
        {
            var w = ActiveWeapon;
            if (w == null) return 0;
            int need = w.weapon.magazineSize - w.loaded;
            int move = Mathf.Min(need, Ammo(w.weapon.ammoType));
            if (move <= 0) return 0;
            w.loaded += move;
            ammo[w.weapon.ammoType] = Ammo(w.weapon.ammoType) - move;
            Changed?.Invoke();
            return move;
        }

        /// <summary>Drops both weapons around a point (on death). Ammo, kits and gold are kept.</summary>
        public void DropAllWeapons(Vector3 position)
        {
            bool any = false;
            for (int i = 0; i < SlotCount; i++)
            {
                if (Slots[i].IsEmpty) continue;
                PickupPool.Spawn(Slots[i].weapon, Slots[i].loaded, DropPoint(position, i));
                Slots[i] = new WeaponSlot();
                any = true;
            }
            ActiveSlot = 0;
            if (any) Changed?.Invoke();
        }

        public void RaiseMessage(string text)
        {
            if (!string.IsNullOrEmpty(text)) Message?.Invoke(text);
        }

        private Vector3 DropPoint(Vector3 around, int index)
        {
            Vector3 side = index == 0 ? transform.right : -transform.right;
            return around + side * 0.8f + transform.forward * 0.3f;
        }

        private static int Cap(ItemDefinition item, int fallback) => item.maxCarry > 0 ? item.maxCarry : fallback;

        private void Took(ItemDefinition item, int amount)
        {
            PickedUp?.Invoke(item, amount);
            Changed?.Invoke();
        }
    }
}
