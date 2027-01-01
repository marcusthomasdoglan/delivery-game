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
            public Material[] Veil; public float Least, Reach, Top; // Draws what fades near the eye. How solid it stays, and how far and high it grows, unscaled.
        }
        private sealed class Batch
        {
            public Bounds Bounds;
            public Part Part;
            public readonly List<Matrix4x4> Instances = new List<Matrix4x4>();
            // Where each group of up to 500 plants stands. Working this out every frame is slow, and plants never move.
            private Bounds[] boxes; private int boxed = -1;
            public Bounds[] Boxes()
            {
                if (boxed == Instances.Count) return boxes;
                boxed = Instances.Count; boxes = new Bounds[(boxed+Group-1)/Group];
                Vector3 middle = Part.Mesh.bounds.center, half = Part.Mesh.bounds.extents;
                for (int i = 0; i < boxed; i++)
                {
                    var m = Instances[i];
                    var reach = new Vector3(
                        Mathf.Abs(m.m00)*half.x + Mathf.Abs(m.m01)*half.y + Mathf.Abs(m.m02)*half.z,
                        Mathf.Abs(m.m10)*half.x + Mathf.Abs(m.m11)*half.y + Mathf.Abs(m.m12)*half.z,
                        Mathf.Abs(m.m20)*half.x + Mathf.Abs(m.m21)*half.y + Mathf.Abs(m.m22)*half.z);
                    var box = new Bounds(m.MultiplyPoint3x4(middle), 2*(reach + Vector3.one*Sway));
                    if (i % Group == 0) boxes[i/Group] = box; else boxes[i/Group].Encapsulate(box);
                }
                return boxes;
            }
        }
        // Most plants one draw may hold, and the room left for the wind, in metres.
        private const int Group = 500; private const float Sway = 1;
        private readonly List<Matrix4x4> around = new List<Matrix4x4>();
        private readonly Plane[] view = new Plane[6];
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
            GeometryUtility.CalculateFrustumPlanes(camera, view);
            if (!aerial) Thin(eye);
            foreach (var batch in batches.Values)
            {
                var p = batch.Part;
                float distance = aerial ? 0 : Vector3.Distance(eye, batch.Bounds.center);
                if (distance < p.Near || distance >= p.Far) continue;
                // Ground cover is under the canopy and a pixel wide from the air.
                if (aerial && p.Low) continue;
                bool shadow = !aerial && distance < p.Shadow;
                var parameters = new RenderParams(p.Material) {
                    camera = camera, receiveShadows = true,
                    shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    lightProbeUsage = LightProbeUsage.Off
                };
                if (p.Veil != null && !aerial && batch.Bounds.SqrDistance(eye) < 100) DrawVeil(batch,parameters,eye);
                var boxes = batch.Boxes();
                for (int i = 0; i < boxes.Length; i++)
                {
                    // Out of view, only plants whose shadow may fall into view still count.
                    if (!shadow && !GeometryUtility.TestPlanesAABB(view, boxes[i])) continue;
                    parameters.worldBounds = boxes[i];
                    Graphics.RenderMeshInstanced(parameters, p.Mesh, p.Submesh, batch.Instances,
                        Mathf.Min(Group, batch.Instances.Count-i*Group), i*Group);
                }
            }
            if (!aerial) { DrawLife(camera); DrawAir(camera); DrawRain(camera); }
        }
        // How deep the eye is in the brush, from 0 to 1, decides how far around it leaves fade and how much.
        private static readonly int VeilShape = Shader.PropertyToID("_Veil");
        private float fading;
        private void Thin(Vector3 eye)
        {
            float deep = 0, least = 1;
            foreach (var batch in batches.Values)
            {
                var p = batch.Part; if (p.Veil == null || batch.Bounds.SqrDistance(eye) > 36) continue;
                least = p.Least;
                foreach (var m in batch.Instances)
                {
                    float x = m.m03-eye.x, z = m.m23-eye.z, size = Mathf.Sqrt(m.m01*m.m01+m.m11*m.m11+m.m21*m.m21), reach = p.Reach*size*1.15f, flat = x*x+z*z;
                    if (flat >= reach*reach) continue;
                    float up = eye.y-m.m13, high = Mathf.Clamp01(up*2+2)*Mathf.Clamp01((p.Top*size+.6f-up)*2);
                    deep = Mathf.Max(deep,(1-Mathf.Sqrt(flat)/reach)*high);
                }
            }
            deep = Mathf.SmoothStep(0,1,Mathf.Clamp01(deep*1.3f)); fading = Mathf.Lerp(1.6f,5.5f,deep);
            Shader.SetGlobalVector(VeilShape,new Vector4(Mathf.Lerp(.2f,1.8f,deep),fading,Mathf.Lerp(Mathf.Lerp(least,1,.3f),least,deep),0));
        }
        private void DrawVeil(Batch batch, RenderParams parameters, Vector3 eye)
        {
            var p = batch.Part; around.Clear();
            foreach (var m in batch.Instances)
            {
                float x = m.m03-eye.x, z = m.m23-eye.z, reach = p.Reach*1.34f*Mathf.Sqrt(m.m01*m.m01+m.m11*m.m11+m.m21*m.m21)+fading+.5f;
                if (x*x+z*z < reach*reach) around.Add(m);
            }
            if (around.Count == 0) return;
            parameters.shadowCastingMode = ShadowCastingMode.Off; // The normal draw still casts it.
            parameters.worldBounds = new Bounds(eye,Vector3.one*20);
            foreach (var copy in p.Veil) for (int i = 0; i < around.Count; i += Group) { parameters.material = copy; Graphics.RenderMeshInstanced(parameters,p.Mesh,p.Submesh,around,Mathf.Min(Group,around.Count-i),i); }
        }

    }
}
