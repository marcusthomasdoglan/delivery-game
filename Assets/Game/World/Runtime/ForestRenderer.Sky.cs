using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World
{
    // Sun, moon, sky, fog and plant glow for the time of day. Everything is put back when the map goes away.
    public sealed partial class ForestRenderer
    {
        // The moon hangs low ahead of arriving players, where the river leaves a gap in the trees.
        private const float MoonPitch = 19, MoonYaw = 6, MoonShadowPitch = 38;
        private RainforestMapSettings settings;
        private SkyLook look;
        private Material sky;
        private ForestLook surfaces;
        private Collider warehouse;
        private float blend, arrival, glow = -1;
        private List<(Material Material, Color Glow)> glowing;
        private Light sun;
        private Color oldSun, oldAmbient, oldFog;
        private float oldIntensity, oldDensity, oldReflections;
        private Quaternion oldRotation;
        private LightShadows oldShadows;
        private bool oldEnabled;
        private FogMode oldMode;
        private AmbientMode oldAmbientMode;
        private Material oldSkybox;

        internal void SetUpSky(RainforestMapSettings s, float arrivalYaw)
        {
            settings = s; arrival = arrivalYaw; surfaces ??= new ForestLook();
            oldEnabled = RenderSettings.fog;
            oldSkybox = RenderSettings.skybox;
            oldMode = RenderSettings.fogMode;
            oldFog = RenderSettings.fogColor;
            oldDensity = RenderSettings.fogDensity;
            oldAmbientMode = RenderSettings.ambientMode;
            oldAmbient = RenderSettings.ambientLight;
            oldReflections = RenderSettings.reflectionIntensity;
            var shader = Resources.Load<Shader>("ForestSky");
            sky = shader ? new Material(shader) { hideFlags = HideFlags.DontSave } : null;
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fog = true;
            foreach (var light in FindObjectsByType<Light>())
                if (light.type == LightType.Directional && light.enabled && light.gameObject.scene == gameObject.scene)
                {
                    sun = light;
                    if (light.name == "WorldSun") break;
                }
            if (!sun)
            {
                sun = new GameObject("Rainforest Sun").AddComponent<Light>();
                sun.transform.SetParent(transform, false);
                sun.type = LightType.Directional;
            }
            oldIntensity = sun.intensity;
            oldSun = sun.color;
            oldRotation = sun.transform.rotation;
            oldShadows = sun.shadows;
            sun.shadows = LightShadows.Soft;
            var zone = GameObject.Find("SafeZone_Warehouse");
            if (zone) warehouse = zone.GetComponent<Collider>();
        }

        internal static SkyLook Look(RainforestMapSettings s, DayPhase phase, float p)
        {
            float Part(float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, p));
            switch (phase)
            {
                case DayPhase.Day: return SkyLook.Blend(s.Day, s.Golden, Part(.5f, 1));
                // Keep the warm midpoint, with a full half of dusk for the sky to cool.
                case DayPhase.Dusk: return p < .5f ? SkyLook.Blend(s.Golden, s.Dusk, Part(0, .5f)) : SkyLook.Blend(s.Dusk, s.Night, Part(.5f, 1));
                case DayPhase.Dawn: return p < .5f ? SkyLook.Blend(s.Night, s.Dawn, Part(0, .5f)) : SkyLook.Blend(s.Dawn, s.Day, Part(.5f, 1));
                default: return s.Night;
            }
        }

        public void ShowTime(DayPhase phase, float progress)
        {
            if (!settings) return;
            Feel();
            look = Mood(Look(settings, phase, progress));
            // It stays ahead of the arriving players all day, so they row into the light, and sinks where the river leads.
            float yaw = arrival + (phase == DayPhase.Day ? Mathf.SmoothStep(62, 15, progress) :
                phase == DayPhase.Dawn ? Mathf.SmoothStep(15, 62, progress * 2) : 15);
            var sunDirection = Quaternion.Euler(-look.SunPitch, yaw, 0) * Vector3.forward;
            var moonDirection = Quaternion.Euler(-MoonPitch, arrival + MoonYaw, 0) * Vector3.forward;
            // Crossfade the single shadow caster along with the sky, even in biomes that hide the moon.
            float moonlight = phase == DayPhase.Night ? 1 :
                phase == DayPhase.Dusk ? Mathf.SmoothStep(0, 1, progress * 2 - 1) :
                phase == DayPhase.Dawn ? Mathf.SmoothStep(1, 0, progress * 2) : 0;
            sun.color = Color.Lerp(look.Sun, settings.MoonLight, moonlight);
            sun.intensity = look.SunIntensity + look.MoonIntensity;
            // Moonlight falls a little steeper than the moon hangs, or no light would reach the ground.
            sun.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(-sunDirection),
                Quaternion.Euler(MoonShadowPitch, arrival + MoonYaw + 180, 0), moonlight);
            ShowAir();
            // Shade is lit by the sky from above and hardly at all from below.
            var shade = look.Ambient.linear;
            RenderSettings.ambientSkyColor = look.Ambient;
            RenderSettings.ambientEquatorColor = Color.Lerp(shade,shade*new Color(.56f,.55f,.52f),look.Split).gamma;
            RenderSettings.ambientGroundColor = Color.Lerp(shade,shade*new Color(.14f,.125f,.05f),look.Split).gamma;
            surfaces.Show(look,Vector3.Slerp(sunDirection, moonDirection, moonlight),moonDirection);
            ShowPicture();
            RenderSettings.fogColor = look.Horizon;
            RenderSettings.reflectionIntensity = oldReflections * look.Reflections;
            SetFog();
            if (sky)
            {
                sky.SetColor("_Top", look.Top);
                sky.SetFloat("_Clouds", look.Clouds);
                sky.SetColor("_Sun", look.Sun * Mathf.Clamp01(look.SunIntensity));
                sky.SetVector("_SunDirection", sunDirection);
                sky.SetVector("_MoonDirection", moonDirection);
                sky.SetFloat("_Moon", look.Moon);
                sky.SetFloat("_Stars", look.Stars);
            }
            if (glowing == null)
            {
                glowing = new List<(Material, Color)>();
                var seen = new HashSet<Material>();
                foreach (var batch in batches.Values)
                    if (seen.Add(batch.Part.Material) && !Shines(batch.Part.Material) && batch.Part.Material.IsKeywordEnabled("_EMISSION"))
                        glowing.Add((batch.Part.Material, batch.Part.Material.GetColor("_EmissionColor")));
            }
            if (Mathf.Approximately(glow, look.Glow)) return;
            glow = look.Glow;
            foreach (var (material, full) in glowing) material.SetColor("_EmissionColor", full * glow);
        }

        public void ShowSky(Camera camera)
        {
            if (!camera || look == null) return;
            Develop(camera);
            camera.clearFlags = sky ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = look.Horizon;
        }

        private void SetFog() => RenderSettings.fogDensity = look.FogDensity * Mathf.Lerp(1, settings.WarehouseFog, blend);

        private void Update()
        {
            if (!Application.isPlaying || look == null || !Camera.main) return;
            if (!warehouse && blend <= 0) return;
            var eye = Camera.main.transform.position;
            bool inside = warehouse && warehouse.enabled && warehouse.ClosestPoint(eye) == eye;
            float next = Mathf.MoveTowards(blend, inside ? 1 : 0, Time.deltaTime/Mathf.Max(.01f,settings.FogBlendSeconds));
            if (next == blend) return;
            blend = next;
            SetFog();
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
            RenderSettings.reflectionIntensity = oldReflections;
            if (sun)
            {
                sun.intensity = oldIntensity;
                sun.color = oldSun;
                sun.shadows = oldShadows;
                sun.transform.rotation = oldRotation;
            }
            ClosePicture(); StopRain();
            surfaces?.Close(); surfaces = null;
            if (sky) { if (Application.isPlaying) Destroy(sky); else DestroyImmediate(sky); }
            settings = null; look = null;
        }
    }
}
