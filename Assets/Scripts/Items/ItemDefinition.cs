using UnityEngine;

namespace BloodAndGold.Items
{
    public enum ItemType { Gold, Ammo, HealthKit, Weapon }
    public enum PickupMode { Auto, AutoMagnet, Tap }
    public enum AmmoType { None, Rifle, Pistol }

    /// <summary>
    /// One asset per kind of item (Create > Blood and Gold > Item Definition).
    /// New loot is a new asset, not new code. Leave World Model empty to get a coloured placeholder cube.
    /// </summary>
    [CreateAssetMenu(menuName = "Blood and Gold/Item Definition", fileName = "Item")]
    public class ItemDefinition : ScriptableObject
    {
        public string displayName = "Item";
        public ItemType type;
        [Tooltip("Auto: taken on contact. Auto + magnet: flies to Jack from further away. Tap: needs the PICK UP button.")]
        public PickupMode pickupMode = PickupMode.Auto;
        [Tooltip("What one pickup holds when a spawner gives no amount: coins, rounds or kits. Weapons: rounds loaded.")]
        [Min(0)] public int defaultAmount = 1;

        [Header("Ammo and weapons")]
        public AmmoType ammoType = AmmoType.None;
        [Tooltip("Ammo: most rounds Jack can carry. Health kits: most kits in the bag.")]
        [Min(0)] public int maxCarry = 0;
        [Tooltip("Weapons: rounds in a full magazine.")]
        [Min(1)] public int magazineSize = 30;
        [Tooltip("Weapons: seconds between shots (0.1 = 600 rounds a minute).")]
        [Min(0.02f)] public float fireInterval = 0.1f;
        [Tooltip("Weapons: keep firing while the button is held. Off = one shot per press.")]
        public bool automatic = true;
        [Tooltip("Weapons: seconds to reload.")]
        [Min(0.1f)] public float reloadSeconds = 2f;
        [Tooltip("Weapons: damage per hit.")]
        [Min(0f)] public float damage = 20f;
        [Tooltip("Weapons: damage multiplier for headshots.")]
        [Min(1f)] public float headshotMultiplier = 2f;
        [Tooltip("Weapons: how far bullets reach, metres.")]
        [Min(1f)] public float range = 120f;
        [Tooltip("Weapons: spread when standing still, degrees from the crosshair centre.")]
        [Min(0f)] public float spreadBase = 0.5f;
        [Tooltip("Weapons: extra spread at full running speed.")]
        [Min(0f)] public float spreadMoving = 1.5f;
        [Tooltip("Weapons: extra spread added by each shot (recovers over time).")]
        [Min(0f)] public float spreadPerShot = 0.3f;
        [Min(0f)] public float spreadMax = 4f;

        [Header("Recoil (weapons)")]
        [Tooltip("Degrees the aim climbs per shot (settles back when you stop firing).")]
        [Min(0f)] public float recoilUp = 0.5f;
        [Tooltip("Random sideways aim kick per shot, degrees.")]
        [Min(0f)] public float recoilSide = 0.2f;
        [Tooltip("Camera shake strength per shot.")]
        [Min(0f)] public float cameraShake = 0.3f;
        [Tooltip("How far the gun jolts back in the hands per shot, metres.")]
        [Min(0f)] public float gunKick = 0.03f;

        [Header("Sound (weapons)")]
        [Tooltip("This weapon's gunfire recording (a burst of shots). Played as recorded, one recorded shot per bullet.")]
        public AudioClip fireSound;
        [Tooltip("Played when this weapon reloads.")]
        public AudioClip reloadSound;
        [Tooltip("Start the reload sound this many seconds in (skips silence at the start of the file).")]
        [Min(0f)] public float reloadSoundStart;
        [Range(0f, 1f)] public float reloadVolume = 0.8f;
        [Range(0f, 1f)] public float fireVolume = 0.8f;

        [Header("Health kits")]
        public float healAmount = 40f;
        public float healDuration = 3f;

        [Header("Look")]
        [Tooltip("Model used on the ground and in Jack's hand. Empty = placeholder cube.")]
        public GameObject worldModel;
        public Color placeholderColor = Color.white;
        public Vector3 placeholderSize = new Vector3(0.3f, 0.3f, 0.3f);
        public Sprite icon;
    }
}
