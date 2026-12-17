using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BloodAndGold.Combat;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Car health and the simple damage model.
    /// - Damage comes from crashes (impact speed above a threshold) and from bullets / explosions (IDamageable).
    /// - Above 60%: Good model. 25-60%: Damaged model, light smoke, 10% less top speed.
    ///   Below 25%: Wrecked model, black smoke, 30% less top speed, slight pull to one side.
    /// - At 0 HP: if the last hit was gunfire or an explosion, the engine catches fire and the car explodes
    ///   a few seconds later (damaging everything nearby). If a crash finished it, the engine just dies and smokes.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public class VehicleHealth : MonoBehaviour, IDamageable
    {
        public enum State { Good, Damaged, Wrecked, Burning, Dead, Destroyed }

        [SerializeField] private float maxHealth = 1000f;
        [Tooltip("The three models: Good, Damaged, Wrecked. Only one is shown.")]
        [SerializeField] private GameObject[] stateModels = new GameObject[3];
        [Range(0f, 1f)] [SerializeField] private float damagedBelow = 0.6f;
        [Range(0f, 1f)] [SerializeField] private float wreckedBelow = 0.25f;

        [Header("Crashes")]
        [Tooltip("Impacts below this change in speed (m/s) do no damage.")]
        [SerializeField] private float minImpactSpeed = 4f;
        [Tooltip("Damage per m/s of impact above the threshold.")]
        [SerializeField] private float damagePerImpactSpeed = 25f;

        [Header("Handling when damaged")]
        [SerializeField] private float damagedPower = 0.9f;
        [SerializeField] private float wreckedPower = 0.7f;
        [Tooltip("Degrees the wrecked car pulls to one side.")]
        [SerializeField] private float wreckedSteerPull = 2.5f;

        [Header("Fire and explosion")]
        [SerializeField] private float burnSeconds = 4f;
        [SerializeField] private float explosionRadius = 7f;
        [Tooltip("Damage at the centre, falling to 0 at the edge.")]
        [SerializeField] private float explosionDamage = 160f;
        [SerializeField] private float explosionForce = 9000f;
        [Tooltip("Body colour multiplier after the explosion (burnt shell).")]
        [SerializeField] private Color burntTint = new Color(0.22f, 0.2f, 0.19f, 1f);

        private VehicleController car;
        private VehicleFX fx;
        private bool lastHitViolent;
        private int shownModel = -1;
        private static readonly Collider[] overlap = new Collider[64];

        public float Current { get; private set; }
        public float Max => maxHealth;
        public State Status { get; private set; } = State.Good;
        public bool IsAlive => Current > 0f;
        /// <summary>Health or state changed.</summary>
        public event System.Action Changed;
        /// <summary>Just before the blast (the driver is thrown out here).</summary>
        public event System.Action Exploding;
        /// <summary>Any bump or crash: impact speed change (m/s) and contact point. Used for crash sounds.</summary>
        public event System.Action<float, Vector3> Impact;

        private void Awake()
        {
            car = GetComponent<VehicleController>();
            fx = GetComponent<VehicleFX>();
            Current = maxHealth;
            ShowModel(0);
        }

        // ---------------------------------------------------------------- damage

        public bool TakeDamage(DamageInfo info)
        {
            if (!IsAlive) return false;
            ApplyDamage(info.amount, true);
            return !IsAlive;
        }

        private void OnCollisionEnter(Collision c)
        {
            if (car.Body == null) return;
            float dv = c.impulse.magnitude / car.Body.mass;
            if (dv > 1.5f) Impact?.Invoke(dv, c.contactCount > 0 ? c.GetContact(0).point : transform.position);
            if (!IsAlive || dv <= minImpactSpeed) return;
            ApplyDamage((dv - minImpactSpeed) * damagePerImpactSpeed, false);
        }

        /// <summary>Damage from any source. violent = gunfire or explosion (can make the car explode).</summary>
        public void ApplyDamage(float amount, bool violent)
        {
            if (!IsAlive || amount <= 0f) return;
            lastHitViolent = violent;
            Current = Mathf.Max(0f, Current - amount);
            UpdateState();
        }

        private void UpdateState()
        {
            float pct = Current / maxHealth;
            if (Current <= 0f)
            {
                car.EngineRunning = false;
                ShowModel(2);
                if (lastHitViolent) { Status = State.Burning; fx?.SetSmoke(2); fx?.SetFire(true); StartCoroutine(BurnThenExplode()); }
                else { Status = State.Dead; fx?.SetSmoke(2); }
            }
            else if (pct < wreckedBelow)
            {
                Status = State.Wrecked;
                car.PowerMultiplier = wreckedPower;
                car.SteerPull = wreckedSteerPull;
                ShowModel(2); fx?.SetSmoke(2);
            }
            else if (pct < damagedBelow)
            {
                Status = State.Damaged;
                car.PowerMultiplier = damagedPower;
                car.SteerPull = 0f;
                ShowModel(1); fx?.SetSmoke(1);
            }
            else
            {
                Status = State.Good;
                car.PowerMultiplier = 1f;
                car.SteerPull = 0f;
                ShowModel(0); fx?.SetSmoke(0);
            }
            Changed?.Invoke();
        }

        private IEnumerator BurnThenExplode()
        {
            yield return new WaitForSeconds(burnSeconds);
            Explode();
        }

        private void Explode()
        {
            Exploding?.Invoke();
            Status = State.Destroyed;
            fx?.SetFire(false);
            Vector3 centre = transform.TransformPoint(0f, 0.8f, 0f);
            fx?.Explode(centre);

            // Hurt everything in range once (closest point decides the falloff).
            Physics.SyncTransforms(); // the driver was just moved out
            int n = Physics.OverlapSphereNonAlloc(centre, explosionRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
            var done = new HashSet<Object>();
            var bodies = new HashSet<Rigidbody>();
            for (int i = 0; i < n; i++)
            {
                var col = overlap[i];
                if (col.transform.IsChildOf(transform)) continue;
                if (col.attachedRigidbody != null) bodies.Add(col.attachedRigidbody);
                var target = col.GetComponentInParent<IDamageable>();
                if (target == null || !target.IsAlive || !done.Add((Object)target)) continue;
                Vector3 p = col.ClosestPoint(centre);
                float falloff = 1f - Mathf.Clamp01(Vector3.Distance(p, centre) / explosionRadius);
                Vector3 dir = (p - centre).sqrMagnitude > 0.0001f ? (p - centre).normalized : Vector3.up;
                target.TakeDamage(new DamageInfo { amount = explosionDamage * falloff, point = p, normal = -dir, direction = dir, source = gameObject });
            }
            foreach (var b in bodies) if (b != car.Body) b.AddExplosionForce(explosionForce, centre, explosionRadius, 1f, ForceMode.Impulse);

            // Throw the shell up a little and leave it burnt and smoking.
            car.Body.AddForce(Vector3.up * car.Body.mass * 5f, ForceMode.Impulse);
            car.Body.AddTorque(new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * car.Body.mass * 1.5f, ForceMode.Impulse);
            TintModel(burntTint);
            fx?.SetSmoke(2);
            Changed?.Invoke();
        }

        // ---------------------------------------------------------------- models

        private void ShowModel(int index)
        {
            if (index == shownModel) return;
            shownModel = index;
            for (int i = 0; i < stateModels.Length; i++)
                if (stateModels[i] != null) stateModels[i].SetActive(i == index);
            var model = stateModels.Length > index ? stateModels[index] : null;
            if (model == null) return;
            car.SetVisualWheels(new[] { Find(model.transform, "Wheel_FL"), Find(model.transform, "Wheel_FR"), Find(model.transform, "Wheel_RL"), Find(model.transform, "Wheel_RR") });
            if (fx != null) fx.SetEnginePoint(Find(model.transform, "FX_Engine"));
        }

        private void TintModel(Color tint)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint);
                block.SetColor("_EmissionColor", Color.black);
                r.SetPropertyBlock(block);
            }
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }
    }
}
