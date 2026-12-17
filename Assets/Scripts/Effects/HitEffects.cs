using UnityEngine;

namespace BloodAndGold.Effects
{
    /// <summary>
    /// Shared bullet effects (one per scene, used by the player and enemies):
    /// - Tracer: a quick streak from the muzzle to the hit.
    /// - Impact: a burst of 10-15 small glowing particles shooting out along the hit normal, shrinking
    ///   and fading over 0.2 s, in any colour (blue for shield, white-yellow for health), plus a small spark star.
    /// All in the same additive glow material as the muzzle flash.
    /// </summary>
    public class HitEffects : MonoBehaviour
    {
        [SerializeField] private int poolSize = 12;
        [SerializeField] private float tracerSeconds = 0.06f;
        [SerializeField] private float tracerWidth = 0.025f;
        [SerializeField] private Color tracerColor = new Color(1f, 0.85f, 0.45f, 0.9f);
        [SerializeField] private float starSize = 0.45f;

        [Header("Impact particles")]
        [SerializeField] private int burstMin = 10;
        [SerializeField] private int burstMax = 15;
        [SerializeField] private float particleLife = 0.2f;
        [SerializeField] private float particleSpeedMin = 2.5f;
        [SerializeField] private float particleSpeedMax = 5.5f;
        [SerializeField] private float particleSizeMin = 0.035f;
        [SerializeField] private float particleSizeMax = 0.07f;
        [Tooltip("How widely the particles fan out around the surface normal (0 = straight out).")]
        [Range(0f, 1.5f)] [SerializeField] private float particleSpread = 0.7f;

        public static readonly Color SurfaceColor = new Color(1f, 0.85f, 0.55f);
        public static readonly Color HealthColor = new Color(1f, 0.95f, 0.65f);
        public static readonly Color ShieldColor = new Color(0.35f, 0.7f, 1f);

        private static HitEffects instance;
        private MuzzleFlash[] stars;
        private LineRenderer[] tracers;
        private float[] tracerShownAt;
        private int nextStar, nextTracer;
        private ParticleSystem sparks;

        /// <summary>The scene's shared effects object (created on first use).</summary>
        public static HitEffects Get(Material glowMaterial)
        {
            if (instance != null) return instance;
            var go = new GameObject("HitEffects");
            instance = go.AddComponent<HitEffects>();
            instance.Build(glowMaterial);
            return instance;
        }

        private void OnDestroy() { if (instance == this) instance = null; }

        private void Build(Material material)
        {
            stars = new MuzzleFlash[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                stars[i] = MuzzleFlash.Create(material, "ImpactStar", false);
                stars[i].transform.SetParent(transform, false);
            }

            tracers = new LineRenderer[poolSize];
            tracerShownAt = new float[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var lr = new GameObject("Tracer").AddComponent<LineRenderer>();
                lr.transform.SetParent(transform, false);
                lr.sharedMaterial = material;
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.startWidth = tracerWidth * 0.4f;
                lr.endWidth = tracerWidth;
                lr.enabled = false;
                tracers[i] = lr;
                tracerShownAt[i] = -1f;
            }

            sparks = GlowParticles.Create("ImpactSparks", material, transform, 256);
            var sol = sparks.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var col = sparks.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var main = sparks.main;
            main.gravityModifier = 0.6f;
        }

        public void Tracer(Vector3 from, Vector3 to)
        {
            var lr = tracers[nextTracer];
            tracerShownAt[nextTracer] = Time.time;
            nextTracer = (nextTracer + 1) % tracers.Length;
            Vector3 start = Vector3.Lerp(from, to, Mathf.Min(0.15f, 1.5f / Mathf.Max(0.1f, Vector3.Distance(from, to))));
            lr.SetPosition(0, start);
            lr.SetPosition(1, to);
            lr.enabled = true;
            Paint(lr, 1f);
        }

        /// <summary>Impact burst at a hit point. Use ShieldColor, HealthColor or SurfaceColor, or any colour.</summary>
        public void Impact(Vector3 point, Vector3 normal, Color color)
        {
            var star = stars[nextStar];
            nextStar = (nextStar + 1) % stars.Length;
            star.PlayAt(point + normal * 0.02f, Quaternion.LookRotation(normal), starSize, color);

            int count = Random.Range(burstMin, burstMax + 1);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (normal + Random.insideUnitSphere * particleSpread).normalized;
                if (Vector3.Dot(dir, normal) < 0.1f) dir = normal;
                p.position = point + normal * 0.02f;
                p.velocity = dir * Random.Range(particleSpeedMin, particleSpeedMax);
                p.startLifetime = particleLife * Random.Range(0.8f, 1.2f);
                p.startSize = Random.Range(particleSizeMin, particleSizeMax);
                p.startColor = color;
                p.rotation = Random.Range(0f, 360f);
                sparks.Emit(p, 1);
            }
        }

        /// <summary>Old signature: red-ish on targets, warm on surfaces.</summary>
        public void Impact(Vector3 point, Vector3 normal, bool damageable) => Impact(point, normal, damageable ? HealthColor : SurfaceColor);

        private void Update()
        {
            for (int i = 0; i < tracers.Length; i++)
            {
                if (!tracers[i].enabled) continue;
                float age = Time.time - tracerShownAt[i];
                if (age > tracerSeconds) { tracers[i].enabled = false; continue; }
                Paint(tracers[i], 1f - age / tracerSeconds);
            }
        }

        private void Paint(LineRenderer lr, float strength)
        {
            var tail = tracerColor; tail.a = 0f;
            var head = tracerColor; head.a *= strength;
            lr.startColor = tail;
            lr.endColor = head;
        }
    }

    /// <summary>Builds a bare world-space particle system that is fed by script (Emit), drawn with the glow material.</summary>
    public static class GlowParticles
    {
        public static ParticleSystem Create(string name, Material material, Transform parent, int maxParticles)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            if (parent != null) go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true; // keeps running (emitting nothing by itself) so script-emitted particles simulate
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startSpeed = 0f;
            main.startLifetime = 1f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(true);
            ps.Play();
            return ps;
        }
    }
}
