using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World
{
    // The dark forest, the rain and the mist change light and air around whoever looks, and nothing for anyone elsewhere.
    public sealed partial class ForestRenderer
    {
        private const float ChangeSeconds = 2.2f; private const int Drops = 2600, Splashes = 700;
        private static readonly int Rings = Shader.PropertyToID("_Rain");
        private static readonly float[] NightLift = { 1.65f,2.05f,.9f };
        internal Func<Vector3, Vector3> Climate { get; set; }
        internal Material Pool { get; set; }
        // Dark, rain and mist around the eye, from 0 to 1.
        public Vector3 Around { get; private set; }
        private Mesh drops; private Material rain; private bool arrived;

        // For pictures: at once, without waiting for the change.
        internal void Stand(Vector3 eye) { if (Climate != null) Around = Climate(eye); }
        private void Feel()
        {
            if (!Application.isPlaying || Climate == null || !Camera.main) return;
            var here = Climate(Camera.main.transform.position); float step = arrived ? Time.deltaTime/ChangeSeconds : 1; arrived = true; var now = Around;
            for (int i = 0; i < 3; i++) now[i] = Mathf.MoveTowards(now[i],here[i],step);
            Around = now;
        }
        // The biome's own look by day, and close to ordinary night when it is night everywhere.
        private SkyLook Mood(SkyLook outside)
        {
            float day = Mathf.InverseLerp(settings.Night.Ambient.grayscale,settings.Day.Ambient.grayscale,outside.Ambient.grayscale); var mixed = outside;
            for (int i = 0; i < 3; i++)
            {
                if (Around[i] <= 0) continue;
                var own = i == 0 ? settings.Dark : i == 1 ? settings.Rain : settings.Mist; var look = SkyLook.Blend(settings.Night,own,day);
                look.Stars = look.Moon = 0; look.MoonIntensity = i == 0 ? 0 : outside.MoonIntensity*.4f; look.SunPitch = outside.SunPitch;
                // Under a closed roof or thick air nothing of the open sky is left: a little more glow in the air keeps shapes readable at night.
                look = Lift(look,Mathf.Lerp(NightLift[i],1,day));
                // Fog never gets thinner than outside, but black night fog must not turn into a wall in the mist.
                look.FogDensity = Mathf.Max(outside.FogDensity,own.FogDensity);
                mixed = SkyLook.Blend(mixed,look,Around[i]);
            }
            return mixed;
        }

        private static SkyLook Lift(SkyLook look, float by) { look.Top *= by; look.Horizon *= by; look.Haze *= by; look.Ambient *= by; return look; }

        internal void SetUpRain(Texture ground, float mapSize)
        {
            var shader = Resources.Load<Shader>("ForestRain"); if (!shader) return;
            rain = new Material(shader) { name = "Forest Rain", hideFlags = HideFlags.DontSave }; rain.SetTexture("_Ground",ground); rain.SetFloat("_MapSize",mapSize);
            var rng = new LayoutRandom(1,140); var own = new List<Vector3>(); var corner = new List<Vector4>(); var triangles = new List<int>();
            for (int i = 0; i < Drops+Splashes; i++)
            {
                var p = new Vector3(rng.Unit(),rng.Unit(),rng.Unit()); float splash = i < Drops ? 0 : 1, r = rng.Unit(); int first = own.Count;
                for (int k = 0; k < 4; k++) { own.Add(p); corner.Add(new Vector4(k == 0 || k == 3 ? -1 : 1,k < 2 ? -1 : 1,splash,r)); }
                triangles.AddRange(new[] { first,first+1,first+2,first,first+2,first+3 });
            }
            drops = new Mesh { name = "Forest Rain", hideFlags = HideFlags.DontSave }; drops.SetVertices(own); drops.SetUVs(0,corner); drops.SetTriangles(triangles,0);
        }
        private void DrawRain(Camera camera)
        {
            if (Pool)
            {
                Pool.SetColor(RiverTop,look.Top); Pool.SetColor(RiverLow,look.Horizon); Pool.SetFloat(Rings,Mathf.Max(.25f,Around.y));
            }
            if (!drops || Around.y < .02f) return;
            rain.SetFloat(Strength,Around.y); rain.SetColor(Tone,Color.Lerp(look.Horizon,Color.white,.25f)*.9f+new Color(.02f,.025f,.03f));
            Graphics.RenderMesh(new RenderParams(rain) { camera = camera, worldBounds = new Bounds(camera.transform.position,Vector3.one*40), receiveShadows = false,
                shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off },drops,0,Matrix4x4.identity);
        }
        private void StopRain()
        {
            foreach (UnityEngine.Object o in new UnityEngine.Object[] { drops,rain }) if (o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            drops = null; rain = null;
        }
    }
}
