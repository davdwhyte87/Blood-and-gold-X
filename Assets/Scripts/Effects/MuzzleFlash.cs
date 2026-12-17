using UnityEngine;

namespace BloodAndGold.Effects
{
    /// <summary>
    /// Stylised cartoon muzzle flash: two crossed flame "petals" along the barrel plus a spiky star
    /// facing forward, in hot yellow-white fading to orange, with an optional short orange light.
    /// The shapes are built in code (no textures). Each shot gets a random roll and length.
    /// </summary>
    [DefaultExecutionOrder(100)] // after WeaponHolder has placed the gun for this frame
    public class MuzzleFlash : MonoBehaviour
    {
        [SerializeField] private float visibleSeconds = 0.05f;
        [SerializeField] private bool useLight = true;
        [SerializeField] private Color lightColor = new Color(1f, 0.7f, 0.3f);
        [SerializeField] private float lightIntensity = 3f;
        [SerializeField] private float lightRange = 3.5f;

        private MeshRenderer meshRenderer;
        private Light flashLight;
        private MaterialPropertyBlock block;
        private float shownAt = -1f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static Mesh sharedMesh;
        private Color tint = Color.white;

        /// <summary>Creates a flash object that uses the given material (BloodAndGold/MuzzleFlash).</summary>
        public static MuzzleFlash Create(Material material, string name = "MuzzleFlash", bool withLight = true)
        {
            var go = new GameObject(name);
            go.SetActive(false); // Awake waits until the first Play, after the settings below
            if (sharedMesh == null) sharedMesh = BuildMesh();
            go.AddComponent<MeshFilter>().sharedMesh = sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var flash = go.AddComponent<MuzzleFlash>();
            flash.useLight = withLight;
            return flash;
        }

        /// <summary>Shows the flash at a fixed spot (impact sparks), facing along rotation's forward.</summary>
        public void PlayAt(Vector3 position, Quaternion rotation, float size, Color color)
        {
            target = null;
            tint = color;
            gameObject.SetActive(true);
            transform.SetPositionAndRotation(position, rotation * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            float s = size * Random.Range(0.8f, 1.2f);
            transform.localScale = new Vector3(s, s, s * 0.6f);
            shownAt = Time.time;
            Apply(1f);
        }

        private void Awake()
        {
            meshRenderer = GetComponent<MeshRenderer>();
            block = new MaterialPropertyBlock();
            if (useLight)
            {
                flashLight = gameObject.AddComponent<Light>();
                flashLight.type = LightType.Point;
                flashLight.color = lightColor;
                flashLight.range = lightRange;
                flashLight.intensity = 0f;
                flashLight.shadows = LightShadows.None;
            }
        }

        /// <summary>Shows the flash at the muzzle, pointing along it. size: 1 for a rifle, about 0.6 for a pistol.</summary>
        public void Play(Transform muzzle, float size)
        {
            if (muzzle == null) return;
            target = muzzle;
            tint = Color.white;
            roll = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            gameObject.SetActive(true);
            float length = Random.Range(0.8f, 1.2f);
            float width = Random.Range(0.9f, 1.1f);
            transform.localScale = new Vector3(width, width, length) * size;
            Follow();
            shownAt = Time.time;
            Apply(1f);
        }

        // Follows the muzzle without being its child, so switching guns can't destroy the flash.
        private Transform target;
        private Quaternion roll;

        private void Follow()
        {
            if (target != null) transform.SetPositionAndRotation(target.position, target.rotation * roll);
        }

        private void LateUpdate() => Follow();

        private void Update()
        {
            float age = Time.time - shownAt;
            if (age > visibleSeconds) { gameObject.SetActive(false); return; }
            // full brightness on the first frame, then a fast fade
            Apply(age < 0.017f ? 1f : 1f - age / visibleSeconds);
        }

        private void Apply(float strength)
        {
            block.SetColor(ColorId, new Color(tint.r, tint.g, tint.b, strength));
            meshRenderer.SetPropertyBlock(block);
            if (flashLight != null) flashLight.intensity = lightIntensity * strength;
        }

        // ------------------------------------------------------------ mesh

        private static readonly Color Core = new Color(1f, 0.97f, 0.8f, 1f);
        private static readonly Color Mid = new Color(1f, 0.72f, 0.2f, 0.9f);
        private static readonly Color Edge = new Color(1f, 0.42f, 0.08f, 0f);

        private static Mesh BuildMesh()
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var c = new System.Collections.Generic.List<Color>();
            var t = new System.Collections.Generic.List<int>();

            // Flame outline along +Z (x = half width, z = distance), drawn as a fan from an inner point.
            Vector2[] flame =
            {
                new Vector2(0.000f, 0.000f), new Vector2(0.045f, 0.050f), new Vector2(0.028f, 0.110f),
                new Vector2(0.065f, 0.185f), new Vector2(0.022f, 0.245f), new Vector2(0.000f, 0.360f),
                new Vector2(-0.022f, 0.245f), new Vector2(-0.065f, 0.185f), new Vector2(-0.028f, 0.110f),
                new Vector2(-0.045f, 0.050f),
            };
            AddFan(v, c, t, flame, new Vector2(0f, 0.11f), false);  // petal in the X-Z plane
            AddFan(v, c, t, flame, new Vector2(0f, 0.11f), true);   // petal in the Y-Z plane

            // Forward-facing star (X-Y plane), 8 spikes, plus a smaller hot core.
            AddStar(v, c, t, 8, 0.095f, 0.035f, 0.01f, Mid, Edge);
            AddStar(v, c, t, 6, 0.045f, 0.02f, 0.012f, Core, new Color(1f, 0.85f, 0.4f, 0.4f));

            var mesh = new Mesh { name = "MuzzleFlashMesh" };
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddFan(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<Color> c,
            System.Collections.Generic.List<int> t, Vector2[] outline, Vector2 centre, bool vertical)
        {
            int start = v.Count;
            v.Add(vertical ? new Vector3(0f, centre.x, centre.y) : new Vector3(centre.x, 0f, centre.y));
            c.Add(Core);
            float maxZ = 0.36f;
            for (int i = 0; i < outline.Length; i++)
            {
                var p = outline[i];
                v.Add(vertical ? new Vector3(0f, p.x, p.y) : new Vector3(p.x, 0f, p.y));
                c.Add(Color.Lerp(Mid, Edge, p.y / maxZ));
            }
            for (int i = 0; i < outline.Length; i++)
            {
                t.Add(start);
                t.Add(start + 1 + i);
                t.Add(start + 1 + (i + 1) % outline.Length);
            }
        }

        private static void AddStar(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<Color> c,
            System.Collections.Generic.List<int> t, int spikes, float outer, float inner, float z, Color centreColor, Color tipColor)
        {
            int start = v.Count;
            v.Add(new Vector3(0f, 0f, z));
            c.Add(centreColor);
            int n = spikes * 2;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                float r = (i % 2 == 0) ? outer : inner;
                v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z));
                c.Add(i % 2 == 0 ? tipColor : Color.Lerp(centreColor, tipColor, 0.4f));
            }
            for (int i = 0; i < n; i++)
            {
                t.Add(start);
                t.Add(start + 1 + i);
                t.Add(start + 1 + (i + 1) % n);
            }
        }
    }
}
