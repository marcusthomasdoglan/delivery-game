using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World
{
    // Mist, fireflies, sun rays and things that shine at night. The time of day decides how strong each one is.
    public sealed partial class ForestRenderer
    {
        internal enum Air { Mist, Fireflies, Rays }
        private static readonly int Strength = Shader.PropertyToID("_Strength"), Tone = Shader.PropertyToID("_Color"), Way = Shader.PropertyToID("_SunWay"), Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly float[] AirDistance = { 130, 60, 80 };
        private readonly List<(Air Kind, Mesh Mesh, Material Material)> air = new List<(Air, Mesh, Material)>();
        private readonly List<(Material Material, Color Shine)> shining = new List<(Material, Color)>();
        private readonly float[] strength = new float[3];
        internal IReadOnlyList<float> AirStrength => strength;

        internal void AddAir(Air kind, Mesh mesh, Material material) => air.Add((kind,mesh,material));
        // This material keeps a glow of its own after dark instead of fading with the plants.
        internal void ShineAtNight(Material material, Color shine) => shining.Add((material,shine));
        private bool Shines(Material material) => shining.Exists(s => s.Material == material);

        private void ShowAir(Vector3 sunDirection)
        {
            strength[0] = look.Mist; strength[1] = look.Fireflies; strength[2] = look.Rays;
            // A low sun would lay the rays flat on the ground.
            var way = sunDirection; way.y = Mathf.Max(way.y,.62f); way.Normalize();
            var haze = Color.Lerp(look.Horizon,Color.white,.12f) + new Color(.035f,.045f,.06f)*look.Moon*(1-look.Glow); haze.a = 1;
            foreach (var (kind,_,material) in air)
            {
                material.SetFloat(Strength,strength[(int)kind]);
                if (kind == Air.Mist) material.SetColor(Tone,haze);
                else if (kind == Air.Rays) { material.SetColor(Tone,look.Sun); material.SetVector(Way,way); }
            }
            foreach (var (material,shine) in shining) material.SetColor(Emission,shine*look.Shine);
        }
        private void DrawAir(Camera camera)
        {
            var eye = camera.transform.position;
            foreach (var (kind,mesh,material) in air)
            {
                if (strength[(int)kind] < .01f || mesh.bounds.SqrDistance(eye) > AirDistance[(int)kind]*AirDistance[(int)kind]) continue;
                Graphics.RenderMesh(new RenderParams(material) { camera = camera, worldBounds = mesh.bounds, receiveShadows = false,
                    shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off },mesh,0,Matrix4x4.identity);
            }
        }
    }
}
