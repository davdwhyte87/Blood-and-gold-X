using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BloodAndGold.Effects
{
    /// <summary>
    /// Visual reactions on a character:
    /// - Flash(colour): a bright rim + solid flash overlay for ~0.1 s on each hit, then back to normal.
    /// - Eliminate(): instead of a ragdoll, over 1 s the model dissolves from the feet up into small squares
    ///   with a glowing cyan edge that sheds cyan pixel particles, then beams out in a column of light.
    /// </summary>
    public class EnemyFX : MonoBehaviour
    {
        [Header("Materials")]
        [Tooltip("BloodAndGold/HitRim")]
        [SerializeField] private Material rimMaterial;
        [Tooltip("BloodAndGold/Dissolve")]
        [SerializeField] private Material dissolveMaterial;
        [Tooltip("BloodAndGold/MuzzleFlash (additive glow for particles and the beam)")]
        [SerializeField] private Material glowMaterial;

        [Header("Hit flash")]
        [SerializeField] private float flashSeconds = 0.1f;

        [Header("Elimination")]
        [SerializeField] private float dissolveSeconds = 1f;
        [SerializeField] private Color edgeColor = new Color(0.25f, 1f, 1f);
        [SerializeField] private float edgeGlow = 2.2f;
        [SerializeField] private float height = 1.9f;
        [SerializeField] private float bodyRadius = 0.32f;
        [Tooltip("Edge particles per second while dissolving.")]
        [SerializeField] private float pixelRate = 140f;
        [Tooltip("When the beam-out starts, as a share of the dissolve.")]
        [Range(0f, 1f)] [SerializeField] private float beamAt = 0.55f;

        private static readonly int AmountId = Shader.PropertyToID("_Amount");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        private static readonly int MinYId = Shader.PropertyToID("_MinY");
        private static readonly int MaxYId = Shader.PropertyToID("_MaxY");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");

        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly List<Material[]> originals = new List<Material[]>();
        private MaterialPropertyBlock block;
        private bool flashing;
        private float flashStart;
        private bool dying;

        public bool IsDying => dying;

        private void Awake() => block = new MaterialPropertyBlock();

        private void CollectRenderers()
        {
            renderers.Clear(); originals.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is LineRenderer) continue;
                if (r.name.StartsWith("Muzzle")) continue;
                renderers.Add(r);
                originals.Add(r.sharedMaterials);
            }
        }

        // ------------------------------------------------------------------ hit flash

        public void Flash(Color color)
        {
            if (dying || rimMaterial == null) return;
            if (!flashing)
            {
                CollectRenderers();
                for (int i = 0; i < renderers.Count; i++)
                {
                    var src = originals[i];
                    var withRim = new Material[src.Length + 1];
                    src.CopyTo(withRim, 0);
                    withRim[src.Length] = rimMaterial;
                    renderers[i].sharedMaterials = withRim;
                }
                flashing = true;
            }
            flashStart = Time.time;
            block.Clear();
            block.SetColor(RimColorId, Color.Lerp(color, Color.white, 0.6f) * 1.5f);
            block.SetFloat(AmountId, 1f);
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(block);
        }

        private void Update()
        {
            if (!flashing) return;
            float t = (Time.time - flashStart) / Mathf.Max(0.01f, flashSeconds);
            if (t >= 1f) { EndFlash(); return; }
            block.SetFloat(AmountId, 1f - t);
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(block);
        }

        private void EndFlash()
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].sharedMaterials = originals[i];
                renderers[i].SetPropertyBlock(null);
            }
            flashing = false;
        }

        // ------------------------------------------------------------------ elimination

        /// <summary>Plays the dissolve + beam-out, then calls onDone (usually: destroy the character).</summary>
        public void Eliminate(System.Action onDone)
        {
            if (dying) return;
            dying = true;
            if (flashing) EndFlash();
            StartCoroutine(EliminateRoutine(onDone));
        }

        private IEnumerator EliminateRoutine(System.Action onDone)
        {
            foreach (var a in GetComponentsInChildren<Animator>()) a.speed = 0f; // hold the last pose
            CollectRenderers();

            float baseY = transform.position.y - 0.05f;
            float topY = baseY + height;
            var instances = new List<Material>();
            Color edge = edgeColor * edgeGlow; edge.a = 1f;
            for (int i = 0; i < renderers.Count; i++)
            {
                var src = originals[i];
                var mats = new Material[src.Length];
                for (int m = 0; m < src.Length; m++)
                {
                    var d = new Material(dissolveMaterial);
                    var s = src[m];
                    if (s != null)
                    {
                        if (s.HasProperty("_BaseMap")) d.SetTexture("_BaseMap", s.GetTexture("_BaseMap"));
                        else if (s.HasProperty("_MainTex")) d.SetTexture("_BaseMap", s.GetTexture("_MainTex"));
                        if (s.HasProperty("_BaseColor")) d.SetColor("_BaseColor", s.GetColor("_BaseColor"));
                    }
                    d.SetFloat(MinYId, baseY);
                    d.SetFloat(MaxYId, topY);
                    d.SetColor(EdgeColorId, edge);
                    d.SetFloat(CutoffId, -0.15f);
                    mats[m] = d;
                    instances.Add(d);
                }
                renderers[i].SetPropertyBlock(null);
                renderers[i].sharedMaterials = mats;
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // edge pixels live outside the character so they outlast it
            ParticleSystem pixels = null;
            if (glowMaterial != null)
            {
                pixels = GlowParticles.Create("DissolvePixels", glowMaterial, null, 512);
                var sol = pixels.sizeOverLifetime; sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
                var col = pixels.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var main = pixels.main; main.gravityModifier = -0.15f; // drift upward
                Destroy(pixels.gameObject, dissolveSeconds + 1.5f);
            }

            bool beamed = false;
            float t = 0f, emitDebt = 0f;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            Vector3 centre = transform.position;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(0.05f, dissolveSeconds);
                float cutoff = Mathf.Lerp(-0.15f, 1.12f, Mathf.Clamp01(t));
                foreach (var m in instances) m.SetFloat(CutoffId, cutoff);

                if (pixels != null && cutoff > 0f && cutoff < 1f)
                {
                    float y = Mathf.Lerp(baseY, topY, cutoff);
                    float radius = bodyRadius * (y - baseY > height * 0.8f ? 0.55f : 1f); // narrower at the head
                    emitDebt += pixelRate * Time.deltaTime;
                    int n = Mathf.FloorToInt(emitDebt);
                    emitDebt -= n;
                    for (int i = 0; i < n; i++)
                    {
                        float a = Random.Range(0f, Mathf.PI * 2f);
                        Vector3 offset = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * Random.Range(0.5f, 1.05f);
                        p.position = new Vector3(centre.x, y, centre.z) + offset + Vector3.up * Random.Range(-0.03f, 0.03f);
                        p.velocity = offset.normalized * Random.Range(0.2f, 0.8f) + Vector3.up * Random.Range(0.4f, 1.6f);
                        p.startLifetime = Random.Range(0.45f, 0.8f);
                        p.startSize = Random.Range(0.03f, 0.06f);
                        p.startColor = Color.Lerp(edgeColor, Color.white, Random.Range(0f, 0.35f));
                        p.rotation = 0f;
                        pixels.Emit(p, 1);
                    }
                }

                if (!beamed && t >= beamAt && glowMaterial != null)
                {
                    beamed = true;
                    BeamOut.Spawn(centre, glowMaterial, edgeColor);
                }
                yield return null;
            }

            foreach (var r in renderers) if (r != null) r.enabled = false;
            yield return new WaitForSeconds(0.1f);
            foreach (var m in instances) Destroy(m);
            onDone?.Invoke();
        }
    }
}
