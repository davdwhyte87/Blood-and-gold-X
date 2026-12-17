using System.Collections.Generic;
using UnityEngine;

namespace BloodAndGold.Items
{
    /// <summary>
    /// Creates and recycles WorldPickup objects so collecting and dropping makes no garbage.
    /// Also builds visuals: the item's World Model, or a coloured placeholder cube.
    /// </summary>
    public static class PickupPool
    {
        private static readonly Stack<WorldPickup> free = new Stack<WorldPickup>();
        private static readonly Dictionary<ItemDefinition, Material> materials = new Dictionary<ItemDefinition, Material>();
        private static Transform root;
        private static Shader litShader;

        /// <summary>Every pickup currently in the world.</summary>
        public static readonly List<WorldPickup> Active = new List<WorldPickup>();

        public static int Layer
        {
            get { int l = LayerMask.NameToLayer("Pickup"); return l >= 0 ? l : 0; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            free.Clear(); Active.Clear(); materials.Clear(); root = null; litShader = null;
        }

        public static WorldPickup Spawn(ItemDefinition item, int amount, Vector3 position)
        {
            if (item == null) return null;
            PickupAnimator.Ensure();
            if (root == null) root = new GameObject("Pickups").transform;

            WorldPickup p = null;
            while (free.Count > 0 && p == null) p = free.Pop();
            if (p == null) p = CreateShell();

            if (p.VisualItem != item)
            {
                if (p.Visual != null) Object.Destroy(p.Visual.gameObject);
                p.Visual = CreateGroundVisual(item, p.transform);
                p.Visual.localPosition = Vector3.up * WorldPickup.HoverHeight;
                p.VisualItem = item;
            }
            p.Setup(item, amount);
            p.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            p.gameObject.SetActive(true);
            Active.Add(p);
            return p;
        }

        public static void Release(WorldPickup p)
        {
            if (p == null) return;
            Active.Remove(p);
            p.gameObject.SetActive(false);
            free.Push(p);
        }

        /// <summary>A model or placeholder cube for an item, with no colliders. Also used for the gun in Jack's hand.</summary>
        public static GameObject CreateVisual(ItemDefinition item, Transform parent)
        {
            GameObject go;
            if (item.worldModel != null)
            {
                go = Object.Instantiate(item.worldModel, parent, false);
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
                foreach (var a in go.GetComponentsInChildren<Animator>(true)) Object.Destroy(a);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.transform.localScale = item.placeholderSize;
                var r = go.GetComponent<Renderer>();
                r.sharedMaterial = MaterialFor(item);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            go.name = item.displayName;
            return go;
        }

        /// <summary>A visual for the ground: models are centred on the pickup so they spin in place.</summary>
        private static Transform CreateGroundVisual(ItemDefinition item, Transform parent)
        {
            var model = CreateVisual(item, parent);
            if (item.worldModel == null) return model.transform;
            var holder = new GameObject(item.displayName).transform;
            holder.SetParent(parent, false);
            model.transform.SetParent(holder, false);
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                Vector3 c = holder.InverseTransformPoint(b.center);
                model.transform.localPosition = -c;
            }
            return holder;
        }

        private static WorldPickup CreateShell()
        {
            var go = new GameObject("Pickup");
            go.layer = Layer;
            go.transform.SetParent(root, false);
            var col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.45f;
            col.center = Vector3.up * WorldPickup.HoverHeight;
            return go.AddComponent<WorldPickup>();
        }

        private static Material MaterialFor(ItemDefinition item)
        {
            if (materials.TryGetValue(item, out var m) && m != null) return m;
            if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(litShader) { name = item.displayName + " (placeholder)", enableInstancing = true };
            m.SetColor("_BaseColor", item.placeholderColor);
            m.SetFloat("_Smoothness", 0.3f);
            materials[item] = m;
            return m;
        }
    }
}
