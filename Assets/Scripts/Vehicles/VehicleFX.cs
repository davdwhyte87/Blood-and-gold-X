using System.Collections;
using UnityEngine;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Damage effects for a car, built in code at start: engine smoke (light grey or thick black) at the FX_Engine point,
    /// engine fire, and a one-off explosion (fireball, smoke cloud, flash of light). No sound yet.
    /// </summary>
    public class VehicleFX : MonoBehaviour
    {
        [SerializeField] private Material smokeMaterial;
        [Tooltip("Additive material for fire and the fireball.")]
        [SerializeField] private Material fireMaterial;
        [SerializeField] private Transform enginePoint;
        [SerializeField] private Color lightSmoke = new Color(0.78f, 0.78f, 0.78f, 0.35f);
        [SerializeField] private Color heavySmoke = new Color(0.1f, 0.1f, 0.1f, 0.6f);
        [SerializeField] private Color fireColor = new Color(1f, 0.5f, 0.12f, 1f);

        private ParticleSystem smoke, fire;
        private int smokeLevel = -1;

        public void SetEnginePoint(Transform point)
        {
            enginePoint = point;
            if (smoke != null) Attach(smoke.transform);
            if (fire != null) Attach(fire.transform);
        }

        private void Awake()
        {
            smoke = Make("EngineSmoke", smokeMaterial, 80);
            var m = smoke.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.gravityModifier = -0.05f;
            Grow(smoke, 1f, 2.6f);
            FadeInOut(smoke);

            fire = Make("EngineFire", fireMaterial, 60);
            m = fire.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.2f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            m.startColor = fireColor;
            Grow(fire, 1f, 0.2f);
            var e = fire.emission; e.rateOverTime = 35f;
            var sh = fire.shape; sh.angle = 20f; sh.radius = 0.35f;
        }

        /// <summary>0 = none, 1 = light grey smoke, 2 = thick black smoke.</summary>
        public void SetSmoke(int level)
        {
            if (level == smokeLevel) return;
            smokeLevel = level;
            if (level <= 0) { smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting); return; }
            var m = smoke.main;
            m.startColor = level == 1 ? lightSmoke : heavySmoke;
            var e = smoke.emission;
            e.rateOverTime = level == 1 ? 8f : 22f;
            if (!smoke.isPlaying) smoke.Play();
        }

        public void SetFire(bool on)
        {
            if (on) { if (!fire.isPlaying) fire.Play(); }
            else fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        public void Explode(Vector3 at)
        {
            var root = new GameObject("CarExplosion").transform;
            root.position = at;

            var ball = Make("Fireball", fireMaterial, 60, root);
            var m = ball.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
            m.startSize = new ParticleSystem.MinMaxCurve(1f, 2.4f);
            m.startColor = fireColor;
            Grow(ball, 1f, 0.3f);
            var sh = ball.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.8f;
            ball.Emit(45);

            var cloud = Make("SmokeCloud", smokeMaterial, 40, root);
            m = cloud.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.5f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            m.startColor = heavySmoke;
            m.gravityModifier = -0.08f;
            Grow(cloud, 1f, 2.2f);
            FadeInOut(cloud);
            sh = cloud.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 1f;
            cloud.Emit(30);

            var light = new GameObject("Flash").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.type = LightType.Point; light.color = new Color(1f, 0.6f, 0.25f); light.range = 14f; light.intensity = 10f;
            StartCoroutine(FadeLight(light, 0.5f));
            Destroy(root.gameObject, 4f);
        }

        private IEnumerator FadeLight(Light light, float seconds)
        {
            float start = light.intensity;
            for (float t = 0f; t < seconds && light != null; t += Time.deltaTime)
            {
                light.intensity = start * (1f - t / seconds);
                yield return null;
            }
            if (light != null) light.enabled = false;
        }

        // ---------------------------------------------------------------- building

        private ParticleSystem Make(string name, Material material, int max, Transform parent = null)
        {
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (parent != null) go.transform.SetParent(parent, false);
            else Attach(go.transform);

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            var m = ps.main;
            m.playOnAwake = false;
            m.loop = parent == null;
            m.duration = 1f;
            m.maxParticles = max;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var e = ps.emission; e.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.25f;
            return ps;
        }

        // Parented to the car itself (not the model) so swapping damage models never switches the effects off.
        private void Attach(Transform t)
        {
            t.SetParent(transform, false);
            t.localPosition = enginePoint != null ? transform.InverseTransformPoint(enginePoint.position) : Vector3.up;
            t.localRotation = Quaternion.Euler(-90f, 0f, 0f); // cone points up
        }

        private static void Grow(ParticleSystem ps, float from, float to)
        {
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
        }

        private static void FadeInOut(ParticleSystem ps)
        {
            var c = ps.colorOverLifetime;
            c.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            c.color = g;
        }
    }
}
