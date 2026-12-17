using UnityEngine;

namespace BloodAndGold.Effects
{
    /// <summary>
    /// "Beam-out": a brief vertical column of light at a spot, with glowing square particles streaming
    /// upward and a short coloured light flash. Cleans itself up after about 1.5 s.
    /// </summary>
    public class BeamOut : MonoBehaviour
    {
        [SerializeField] private float lifetime = 0.7f;
        [SerializeField] private float beamHeight = 7f;
        [SerializeField] private float beamWidth = 0.75f;
        [SerializeField] private float particleSeconds = 0.5f;
        [SerializeField] private float particleRate = 160f;
        [SerializeField] private float lightIntensity = 6f;

        private Color color;
        private Transform beam;
        private MeshRenderer beamRenderer;
        private MaterialPropertyBlock block;
        private ParticleSystem column;
        private Light flash;
        private float start;
        private float emitDebt;
        private static Mesh beamMesh;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static BeamOut Spawn(Vector3 position, Material glowMaterial, Color color)
        {
            var go = new GameObject("BeamOut");
            go.transform.position = position;
            var b = go.AddComponent<BeamOut>();
            b.Build(glowMaterial, color);
            return b;
        }

        private void Build(Material material, Color c)
        {
            color = c;
            start = Time.time;
            block = new MaterialPropertyBlock();

            if (beamMesh == null) beamMesh = BuildBeamMesh();
            beam = new GameObject("Beam").transform;
            beam.SetParent(transform, false);
            beam.gameObject.AddComponent<MeshFilter>().sharedMesh = beamMesh;
            beamRenderer = beam.gameObject.AddComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = material;
            beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beamRenderer.receiveShadows = false;

            column = GlowParticles.Create("BeamParticles", material, transform, 400);
            var sol = column.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var col = column.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            flash = gameObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = c;
            flash.range = 6f;
            flash.intensity = lightIntensity;
            flash.shadows = LightShadows.None;
            transform.Translate(0f, 0f, 0f);

            Destroy(gameObject, Mathf.Max(lifetime, particleSeconds) + 1.2f);
        }

        private void Update()
        {
            if (beam == null || beamRenderer == null || column == null || flash == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            float age = Time.time - start;
            float t = Mathf.Clamp01(age / lifetime);

            // beam: snaps open wide, then narrows to a thin line and fades
            float width = t < 0.15f ? Mathf.Lerp(0.2f, 1f, t / 0.15f) : Mathf.Lerp(1f, 0.05f, (t - 0.15f) / 0.85f);
            float tall = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(t / 0.2f));
            beam.localScale = new Vector3(width * beamWidth, tall * beamHeight, width * beamWidth);
            beam.Rotate(0f, 240f * Time.deltaTime, 0f);
            block.SetColor(ColorId, new Color(color.r, color.g, color.b, 1f - t));
            beamRenderer.SetPropertyBlock(block);
            beamRenderer.enabled = t < 1f;

            flash.intensity = lightIntensity * (1f - t);
            flash.enabled = t < 1f;

            if (age < particleSeconds)
            {
                emitDebt += particleRate * Time.deltaTime;
                int n = Mathf.FloorToInt(emitDebt);
                emitDebt -= n;
                var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
                for (int i = 0; i < n; i++)
                {
                    Vector2 r = Random.insideUnitCircle * 0.45f;
                    p.position = transform.position + new Vector3(r.x, Random.Range(0f, 0.6f), r.y);
                    p.velocity = new Vector3(r.x * 0.4f, Random.Range(3f, 7f), r.y * 0.4f);
                    p.startLifetime = Random.Range(0.6f, 1.0f);
                    p.startSize = Random.Range(0.04f, 0.09f);
                    p.startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.5f));
                    column.Emit(p, 1);
                }
            }
        }

        // Two crossed vertical quads, 1 m wide and 1 m tall (scaled at runtime), bright core at the bottom
        // fading to clear at the top and the sides.
        private static Mesh BuildBeamMesh()
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var c = new System.Collections.Generic.List<Color>();
            var t = new System.Collections.Generic.List<int>();
            Color core = new Color(1f, 1f, 1f, 1f), side = new Color(1f, 1f, 1f, 0f), top = new Color(1f, 1f, 1f, 0f);
            for (int q = 0; q < 2; q++)
            {
                Vector3 across = q == 0 ? Vector3.right : Vector3.forward;
                int s = v.Count;
                // 3 columns (left edge, centre, right edge) x 2 rows (bottom, top)
                v.Add(-across * 0.5f); c.Add(side);
                v.Add(Vector3.zero); c.Add(core);
                v.Add(across * 0.5f); c.Add(side);
                v.Add(-across * 0.5f + Vector3.up); c.Add(top);
                v.Add(Vector3.up); c.Add(new Color(1f, 1f, 1f, 0.15f));
                v.Add(across * 0.5f + Vector3.up); c.Add(top);
                t.AddRange(new[] { s, s + 3, s + 1, s + 1, s + 3, s + 4, s + 1, s + 4, s + 2, s + 2, s + 4, s + 5 });
            }
            var mesh = new Mesh { name = "BeamMesh" };
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
