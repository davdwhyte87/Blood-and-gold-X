using UnityEngine;
using UnityEngine.AI;
using BloodAndGold.Combat;

namespace BloodAndGold.AI
{
    /// <summary>Spawns a guard here and spawns a new one a while after it is eliminated.</summary>
    public class GuardSpawnPoint : MonoBehaviour
    {
        public GameObject guardPrefab;
        [Min(0f)] public float respawnSeconds = 10f;
        [SerializeField] private bool spawnOnStart = true;

        private GameObject current;

        private void Start()
        {
            if (spawnOnStart) Spawn();
        }

        public void Spawn()
        {
            if (current != null || guardPrefab == null) return;
            Vector3 pos = transform.position;
            if (NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas)) pos = hit.position;
            current = Instantiate(guardPrefab, pos, transform.rotation);
            var health = current.GetComponent<EnemyHealth>();
            if (health != null) health.Died += OnDied;
        }

        private void OnDied(EnemyHealth h)
        {
            current = null;
            if (respawnSeconds > 0f && isActiveAndEnabled) Invoke(nameof(Spawn), respawnSeconds);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.4f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.9f, transform.position + Vector3.up * 0.9f + transform.forward * 0.8f);
        }
    }
}
