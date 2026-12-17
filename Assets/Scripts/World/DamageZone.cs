using UnityEngine;
using BloodAndGold.Player;

namespace BloodAndGold.World
{
    /// <summary>Test zone that hurts the player while he stands in it (for trying health kits). Needs a BoxCollider.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public class DamageZone : MonoBehaviour
    {
        [SerializeField] private float damagePerSecond = 20f;
        [SerializeField] private float tick = 0.25f;

        private BoxCollider box;
        private readonly Collider[] hits = new Collider[8];
        private float next;

        private void Awake()
        {
            box = GetComponent<BoxCollider>();
            box.isTrigger = true;
        }

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + tick;
            Vector3 centre = transform.TransformPoint(box.center);
            Vector3 half = Vector3.Scale(box.size * 0.5f, transform.lossyScale);
            int n = Physics.OverlapBoxNonAlloc(centre, half, hits, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var health = hits[i].GetComponentInParent<PlayerHealth>();
                if (health != null) { health.Damage(damagePerSecond * tick); break; }
            }
        }
    }
}
