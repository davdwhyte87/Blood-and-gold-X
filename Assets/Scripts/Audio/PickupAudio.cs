using UnityEngine;
using BloodAndGold.Effects;
using BloodAndGold.Items;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Plays the pickup sound that belongs to the kind of item Jack picked up: gold, ammo, health kit or
    /// weapon. A slot left empty plays nothing. Pickups of the same kind that land together (e.g. a pile of
    /// gold pulled in at once) play one sound.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public class PickupAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip goldSound;
        [SerializeField] private AudioClip ammoSound;
        [SerializeField] private AudioClip healthKitSound;
        [Tooltip("Leave empty for no sound until a proper gun pickup sound (e.g. a gun being cocked) is added.")]
        [SerializeField] private AudioClip weaponSound;
        [Range(0f, 1f)] [SerializeField] private float volume = 0.8f;
        [Tooltip("Pickups of the same kind closer together than this play one sound.")]
        [SerializeField] private float minGap = 0.08f;

        private Inventory inventory;
        private AudioSource src;
        private readonly float[] lastPlay = { -10f, -10f, -10f, -10f };

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.priority = 40;
            BloodAndGold.Audio.AudioRouting.Route(src, BloodAndGold.Audio.SoundChannel.Pickups);
        }

        private void OnEnable() { if (inventory != null) inventory.PickedUp += OnPickedUp; }
        private void OnDisable() { if (inventory != null) inventory.PickedUp -= OnPickedUp; }

        private void OnPickedUp(ItemDefinition item, int amount)
        {
            if (item == null) return;
            AudioClip clip;
            switch (item.type)
            {
                case ItemType.Gold: clip = goldSound; break;
                case ItemType.Ammo: clip = ammoSound; break;
                case ItemType.HealthKit: clip = healthKitSound; break;
                default: clip = weaponSound; break;
            }
            int k = (int)item.type;
            if (clip == null || Time.time - lastPlay[k] < minGap) return;
            lastPlay[k] = Time.time;
            src.PlayOneShot(clip, volume);
        }
    }
}
