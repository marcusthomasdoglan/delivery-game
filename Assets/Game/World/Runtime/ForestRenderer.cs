using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World
{
    [ExecuteAlways]
    public sealed partial class ForestRenderer : MonoBehaviour
    {
        internal sealed class Part
        {
            public Matrix4x4 Local;
            public Mesh Mesh;
            public Material Material;
            public int Submesh;
            public float Near, Far, Shadow;
            public bool Low, Carpet;
        }
        private sealed class Batch
        {
            public Bounds Bounds;
            public Part Part;
            public readonly List<Matrix4x4> Instances = new List<Matrix4x4>();
        }
        private readonly Dictionary<(int, int, Mesh, Material, int, float, float), Batch> batches = new Dictionary<(int, int, Mesh, Material, int, float, float), Batch>();
        internal void Add(Vector3 position, Matrix4x4 matrix, Part part)
        {
            var key = (Mathf.FloorToInt(position.x/24), Mathf.FloorToInt(position.z/24),
                part.Mesh, part.Material, part.Submesh, part.Near, part.Far);
            if (!batches.TryGetValue(key, out var batch))
            {
                batch = new Batch { Part = part, Bounds = new Bounds(position, Vector3.zero) };
                batches.Add(key, batch);
            }
            batch.Bounds.Encapsulate(position);
            batch.Instances.Add(matrix * part.Local);
        }
        // Hands out one tile's instance list, so dense cover skips a lookup per clump.
        internal List<Matrix4x4> Open(Vector3 center, Part part)
        {
            var batch = new Batch { Part = part, Bounds = new Bounds(center, Vector3.zero) };
            batches.Add((Mathf.FloorToInt(center.x/24), Mathf.FloorToInt(center.z/24),
                part.Mesh, part.Material, part.Submesh, part.Near, part.Far), batch);
            return batch.Instances;
        }
        internal IEnumerable<(Part, List<Matrix4x4>)> Carpet()
        {
            foreach (var batch in batches.Values)
                if (batch.Part.Carpet) yield return (batch.Part, batch.Instances);
        }
        private void LateUpdate()
        {
            if (Application.isPlaying)
            {
                var view = Camera.main;
                ShowSky(view);
                Draw(view, false);
            }
#if UNITY_EDITOR
            else if (UnityEditor.SceneView.lastActiveSceneView != null)
                Draw(UnityEditor.SceneView.lastActiveSceneView.camera, false);
#endif
        }
        public void Draw(Camera camera, bool aerial)
        {
            if (!camera || !SystemInfo.supportsInstancing) return;
            Vector3 eye = camera.transform.position;
            foreach (var batch in batches.Values)
            {
                var p = batch.Part;
                float distance = aerial ? 0 : Vector3.Distance(eye, batch.Bounds.center);
                if (distance < p.Near || distance >= p.Far) continue;
                // Ground cover is under the canopy and a pixel wide from the air.
                if (aerial && p.Low) continue;
                var parameters = new RenderParams(p.Material) {
                    camera = camera, receiveShadows = true,
                    shadowCastingMode = !aerial && distance < p.Shadow ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    lightProbeUsage = LightProbeUsage.Off
                };
                for (int i = 0; i < batch.Instances.Count; i += 500)
                    Graphics.RenderMeshInstanced(parameters, p.Mesh, p.Submesh, batch.Instances,
                        Mathf.Min(500, batch.Instances.Count-i), i);
            }
            if (!aerial) DrawAir(camera);
        }

    }
}
