using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World
{
    [ExecuteAlways]
    public sealed class ForestRenderer : MonoBehaviour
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
                // With no skybox the camera clears to this color, so the sky matches the fog.
                if (view && settings) view.backgroundColor = settings.Fog;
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
        }

        private RainforestMapSettings settings;
        private Collider warehouse;
        private float blend;
        private Light moon;
        private Color oldMoon, oldAmbient, oldFog;
        private float oldIntensity, oldDensity;
        private Quaternion oldRotation;
        private LightShadows oldShadows;
        private bool oldEnabled;
        private FogMode oldMode;
        private AmbientMode oldAmbientMode;
        private Material oldSkybox;
        internal void Night(RainforestMapSettings s)
        {
            settings = s;
            oldEnabled = RenderSettings.fog;
            oldSkybox = RenderSettings.skybox;
            RenderSettings.skybox = null;
            oldMode = RenderSettings.fogMode;
            oldFog = RenderSettings.fogColor;
            oldDensity = RenderSettings.fogDensity;
            oldAmbientMode = RenderSettings.ambientMode;
            oldAmbient = RenderSettings.ambientLight;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = s.Ambient;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = s.Fog;
            RenderSettings.fogDensity = s.FogDensity;
            RenderSettings.fog = true;
            foreach (var light in FindObjectsByType<Light>())
                if (light.type == LightType.Directional && light.enabled && light.gameObject.scene == gameObject.scene)
                {
                    moon = light;
                    if (light.name == "WorldSun") break;
                }
            if (!moon)
            {
                moon = new GameObject("Rainforest Moon").AddComponent<Light>();
                moon.transform.SetParent(transform, false);
                moon.type = LightType.Directional;
            }
            oldIntensity = moon.intensity;
            oldMoon = moon.color;
            oldRotation = moon.transform.rotation;
            oldShadows = moon.shadows;
            moon.color = s.Moon;
            moon.intensity = s.MoonIntensity;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(57,-35,0);
            var zone = GameObject.Find("SafeZone_Warehouse");
            if (zone) warehouse = zone.GetComponent<Collider>();
        }
        private void Update()
        {
            if (!Application.isPlaying || !settings || !Camera.main) return;
            if (!warehouse && blend <= 0) return;
            var eye = Camera.main.transform.position;
            bool inside = warehouse && warehouse.enabled && warehouse.ClosestPoint(eye) == eye;
            float next = Mathf.MoveTowards(blend, inside ? 1 : 0, Time.deltaTime/Mathf.Max(.01f,settings.FogBlendSeconds));
            if (next == blend) return;
            blend = next;
            RenderSettings.fogDensity = settings.FogDensity * Mathf.Lerp(1,settings.WarehouseFog,blend);
        }
        private void OnDisable()
        {
            if (!settings) return;
            RenderSettings.fog = oldEnabled;
            RenderSettings.skybox = oldSkybox;
            RenderSettings.fogMode = oldMode;
            RenderSettings.fogDensity = oldDensity;
            RenderSettings.fogColor = oldFog;
            RenderSettings.ambientMode = oldAmbientMode;
            RenderSettings.ambientLight = oldAmbient;
            if (moon)
            {
                moon.intensity = oldIntensity;
                moon.color = oldMoon;
                moon.shadows = oldShadows;
                moon.transform.rotation = oldRotation;
            }
            settings = null;
        }
    }
}
