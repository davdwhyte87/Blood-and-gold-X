using UnityEngine;
using UnityEngine.AI;
using BloodAndGold.Effects;
using BloodAndGold.Items;

namespace BloodAndGold.Combat
{
    /// <summary>
    /// Enemy shield + health. Hits drain the shield first (blue hit sparks), then health (white-yellow).
    /// Each hit flashes the model; at zero health the enemy stops, drops loot, plays the dissolve and
    /// beam-out (EnemyFX) and is destroyed.
    /// </summary>
    public class EnemyHealth : MonoBehaviour, IDamageable, IHitFeedback
    {
        [SerializeField] private float maxShield = 50f;
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private Color shieldHitColor = new Color(0.35f, 0.7f, 1f);
        [SerializeField] private Color healthHitColor = new Color(1f, 0.95f, 0.65f);

        [Header("Sound")]
        [Tooltip("Played where the enemy stands when eliminated (a random one).")]
        [SerializeField] private AudioClip[] eliminationSounds;
        [Range(0f, 1f)] [SerializeField] private float eliminationVolume = 0.9f;
        private static int lastEliminationClip = -1;

        public float Shield { get; private set; }
        public float Health { get; private set; }
        public float MaxShield => maxShield;
        public float MaxHealth => maxHealth;
        public bool IsAlive => Health > 0f;

        /// <summary>Every enemy in the scene (used by aim assist).</summary>
        public static readonly System.Collections.Generic.List<EnemyHealth> All = new System.Collections.Generic.List<EnemyHealth>();
        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }
        public Color LastHitColor { get; private set; } = Color.white;

        public event System.Action<DamageInfo> Damaged;
        public event System.Action<EnemyHealth> Died;

        private EnemyFX fx;
        private Animator animator;
        private bool hasHitParam;
        private static readonly int HitHash = Animator.StringToHash("Hit");

        private void Awake()
        {
            Shield = maxShield;
            Health = maxHealth;
            fx = GetComponent<EnemyFX>();
            animator = GetComponentInChildren<Animator>();
            if (animator != null) foreach (var p in animator.parameters) if (p.nameHash == HitHash) hasHitParam = true;
        }

        public bool TakeDamage(DamageInfo info)
        {
            if (!IsAlive || info.amount <= 0f) return false;
            float left = info.amount;
            if (Shield > 0f)
            {
                float s = Mathf.Min(Shield, left);
                Shield -= s;
                left -= s;
                LastHitColor = shieldHitColor;
            }
            else LastHitColor = healthHitColor;
            if (left > 0f) Health = Mathf.Max(0f, Health - left);

            if (fx != null) fx.Flash(LastHitColor);
            Flinch();
            Damaged?.Invoke(info);

            if (Health > 0f) return false;
            Die();
            return true;
        }

        /// <summary>Upper-body hit reaction, unless one is already playing.</summary>
        private void Flinch()
        {
            if (!hasHitParam || Health <= 0f || animator.layerCount < 2) return;
            var st = animator.GetCurrentAnimatorStateInfo(1);
            if (st.IsName("Hit") || animator.IsInTransition(1)) return;
            animator.SetTrigger(HitHash);
        }

        private void Die()
        {
            Died?.Invoke(this);
            foreach (var mb in GetComponents<MonoBehaviour>())
                if (mb is AI.EnemyAI || mb is AI.EnemyWeapon) mb.enabled = false;
            var agent = GetComponent<NavMeshAgent>();
            if (agent != null && agent.isOnNavMesh) { agent.isStopped = true; agent.enabled = false; }
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            var dropper = GetComponent<EnemyLootDropper>();
            if (dropper != null) dropper.DropLoot();
            WorldSound.Play(WorldSound.Pick(eliminationSounds, ref lastEliminationClip), transform.position + Vector3.up, eliminationVolume);

            if (fx != null)
            {
                fx.Eliminate(() => Destroy(gameObject));
                Destroy(gameObject, 3f); // failsafe: never leave a dead guard behind
            }
            else Destroy(gameObject);
        }
    }
}
