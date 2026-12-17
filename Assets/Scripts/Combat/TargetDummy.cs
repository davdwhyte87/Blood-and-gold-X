using UnityEngine;
using BloodAndGold.Items;

namespace BloodAndGold.Combat
{
    /// <summary>
    /// Shooting target for testing hits: takes damage, flashes and wobbles when hit, falls over at zero
    /// health, drops loot (EnemyLootDropper, if present) and stands back up after a few seconds.
    /// Stands in for enemies until they exist.
    /// </summary>
    public class TargetDummy : MonoBehaviour, IDamageable
    {
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float respawnSeconds = 4f;
        [Tooltip("The visible part that flashes, wobbles and falls over.")]
        [SerializeField] private Transform body;
        [SerializeField] private Color hitColor = new Color(1f, 0.25f, 0.2f);

        private float health;
        private Renderer[] renderers;
        private MaterialPropertyBlock block;
        private float flash;
        private Vector3 wobbleAxis;
        private float wobble;
        private float fallen;          // 0 standing, 1 lying down
        private float deadUntil = -1f;
        private Collider[] colliders;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private Color baseColor = Color.white;

        public bool IsAlive => health > 0f;
        public float Health => health;
        public float MaxHealth => maxHealth;

        private void Awake()
        {
            if (body == null) body = transform;
            renderers = body.GetComponentsInChildren<Renderer>();
            colliders = GetComponentsInChildren<Collider>();
            block = new MaterialPropertyBlock();
            if (renderers.Length > 0 && renderers[0].sharedMaterial != null && renderers[0].sharedMaterial.HasProperty(BaseColorId))
                baseColor = renderers[0].sharedMaterial.GetColor(BaseColorId);
            health = maxHealth;
        }

        public bool TakeDamage(DamageInfo info)
        {
            if (!IsAlive) return false;
            health = Mathf.Max(0f, health - info.amount);
            flash = 1f;
            Vector3 dir = info.direction; dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f) wobbleAxis = Vector3.Cross(Vector3.up, dir.normalized);
            wobble = Mathf.Min(wobble + 8f, 14f);
            if (health > 0f) return false;

            deadUntil = Time.time + respawnSeconds;
            foreach (var c in colliders) c.enabled = false;
            var dropper = GetComponent<EnemyLootDropper>();
            if (dropper != null) dropper.DropLoot();
            return true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (!IsAlive && Time.time >= deadUntil)
            {
                health = maxHealth;
                foreach (var c in colliders) c.enabled = true;
            }

            fallen = Mathf.MoveTowards(fallen, IsAlive ? 0f : 1f, dt * (IsAlive ? 2f : 4f));
            wobble = Mathf.MoveTowards(wobble, 0f, dt * 40f);
            float sway = Mathf.Sin(Time.time * 30f) * wobble;
            Vector3 axis = wobbleAxis.sqrMagnitude > 0f ? wobbleAxis : Vector3.right;
            body.localRotation = Quaternion.AngleAxis(fallen * 85f + sway, axis);

            if (flash > 0f || block != null)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
                block.SetColor(BaseColorId, Color.Lerp(baseColor, hitColor, flash));
                foreach (var r in renderers) r.SetPropertyBlock(block);
            }
        }
    }
}
