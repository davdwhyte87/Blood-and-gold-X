using System.Collections;
using UnityEngine;
using BloodAndGold.Player;

namespace BloodAndGold.Items
{
    /// <summary>
    /// Opened with the PICK UP button: rolls its loot table and pops 3 to 5 items out of the chest in an arc.
    /// Needs a trigger collider on the Pickup layer (a child is fine) so Jack's collector finds it.
    /// </summary>
    public class Chest : MonoBehaviour, IInteractable
    {
        public LootTable lootTable;
        [Min(1)] public int minItems = 3;
        [Min(1)] public int maxItems = 5;
        public float scatterRadius = 1.4f;
        [Tooltip("Optional lid that tips open.")]
        [SerializeField] private Transform lid;
        [Tooltip("Seconds until the chest can be opened again. 0 = once only.")]
        [Min(0f)] public float refillSeconds = 0f;

        [Header("Opening")]
        [Tooltip("One of these plays at random when the chest opens.")]
        public AudioClip[] openSounds;
        [Range(0f, 1f)] public float openVolume = 1f;
        [Tooltip("Height of the chest opening the loot pops out of.")]
        public float popOutHeight = 0.5f;
        [Tooltip("How high the loot flies above that.")]
        public float arcHeight = 0.9f;
        [Tooltip("Flight time of each item, seconds.")]
        public float flightTime = 0.5f;
        [Tooltip("Delay between items popping out, seconds.")]
        public float stagger = 0.08f;

        private bool opened;
        private Quaternion lidClosed;
        private AudioSource source;

        public string InteractLabel => "Open chest";
        public Vector3 Position => transform.position;
        public bool CanInteract => !opened && lootTable != null;

        private void Awake()
        {
            if (lid != null) lidClosed = lid.localRotation;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 3f;
            source.maxDistance = 40f;
            BloodAndGold.Audio.AudioRouting.Route(source, BloodAndGold.Audio.SoundChannel.Pickups);
            source.rolloffMode = AudioRolloffMode.Linear;
        }

        public void Interact(PickupCollector by)
        {
            if (!CanInteract) return;
            opened = true;
            if (openSounds != null && openSounds.Length > 0)
            {
                var clip = openSounds[Random.Range(0, openSounds.Length)];
                if (clip != null) source.PlayOneShot(clip, openVolume);
            }
            int count = Random.Range(minItems, Mathf.Max(minItems, maxItems) + 1);
            float start = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                if (!lootTable.Roll(out var item, out int amount)) continue;
                float angle = start + i * (360f / count);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Vector3 pos = transform.position + dir * scatterRadius;
                pos.y = transform.position.y;
                Vector3 from = transform.position + Vector3.up * popOutHeight;
                var p = PickupPool.Spawn(item, amount, from);
                if (p != null) StartCoroutine(PopOut(p, from, pos, i * stagger));
            }
            if (lid != null) lid.localRotation = lidClosed * Quaternion.Euler(-100f, 0f, 0f);
            if (by != null) by.Inventory.RaiseMessage("Chest opened");
            if (refillSeconds > 0f) Invoke(nameof(Refill), refillSeconds);
        }

        /// <summary>Flies a pickup from the chest to its landing spot; it can't be collected until it lands.</summary>
        private IEnumerator PopOut(WorldPickup p, Vector3 from, Vector3 to, float delay)
        {
            var col = p.GetComponent<Collider>();
            if (col != null) col.enabled = false;
            if (p.Visual != null) p.Visual.gameObject.SetActive(delay <= 0f);
            if (delay > 0f)
            {
                yield return new WaitForSeconds(delay);
                if (p == null || !p.gameObject.activeInHierarchy) yield break;
                if (p.Visual != null) p.Visual.gameObject.SetActive(true);
            }
            float t = 0f;
            while (t < 1f)
            {
                if (p == null || !p.gameObject.activeInHierarchy) yield break;
                t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, flightTime));
                Vector3 pos = Vector3.Lerp(from, to, t);
                pos.y += arcHeight * 4f * t * (1f - t);
                p.transform.position = pos;
                yield return null;
            }
            if (col != null) col.enabled = true;
        }

        private void Refill()
        {
            opened = false;
            if (lid != null) lid.localRotation = lidClosed;
        }
    }
}
