using UnityEditor;
using UnityEngine;

namespace BloodAndGold.EditorTools
{
    /// <summary>
    /// On model import, turns meshes named UCX_* (collision shapes from Blender, Unreal style) into
    /// invisible convex MeshColliders instead of visible grey meshes.
    /// </summary>
    public class UCXColliderImport : AssetPostprocessor
    {
        private void OnPostprocessModel(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("UCX_")) continue;
                var mf = t.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                var r = t.GetComponent<Renderer>();
                if (r != null) Object.DestroyImmediate(r);
                if (mf != null) Object.DestroyImmediate(mf);
                if (mesh != null)
                {
                    var col = t.gameObject.AddComponent<MeshCollider>();
                    col.sharedMesh = mesh;
                    col.convex = true;
                }
            }
        }
    }
}
