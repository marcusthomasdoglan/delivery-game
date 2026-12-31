using UnityEngine;

namespace DeliveryGame.World
{
    // Everything that changes with the time of day. The map blends from one look to the next.
    [System.Serializable]
    public sealed class SkyLook
    {
        [Tooltip("The horizon is also the fog color, so distant trees melt into the sky.")]
        public Color Top, Horizon, Ambient, Sun = Color.white;
        [Tooltip("Haze when looking toward the sun. The horizon color is for looking away from it.")]
        public Color Haze;
        public float SunIntensity, SunPitch, MoonIntensity, FogDensity;
        [Tooltip("Share of the plants' own faint glow, which keeps them readable in shade by day.")]
        [Range(0, 1)] public float Glow = 1;
        [Range(0, 1)] public float Reflections = 1, Moon, Stars;

        [Tooltip("Low mist over the water, shafts of sunlight between the trees, fireflies, and the glow of the mushrooms.")]
        [Range(0, 1.5f)] public float Mist, Rays, Fireflies, Shine;
        [Tooltip("Butterflies and birds: 1 all of them, 0 asleep.")]
        [Range(0, 1)] public float Life;

        [Tooltip("The finished picture: brightness in stops, contrast and color in percent, glow around bright things, and how far shade is lit by the sky from above instead of evenly.")]
        public float Exposure, Contrast, Saturation, Bloom, Split, Clouds;

        public static SkyLook Blend(SkyLook a, SkyLook b, float t)
        {
            float L(float x, float y) => Mathf.Lerp(x, y, t);
            return new SkyLook {
                Top = Color.Lerp(a.Top, b.Top, t), Horizon = Color.Lerp(a.Horizon, b.Horizon, t),
                Ambient = Color.Lerp(a.Ambient, b.Ambient, t), Haze = Color.Lerp(a.Haze, b.Haze, t), Sun = Color.Lerp(a.Sun, b.Sun, t),
                SunIntensity = L(a.SunIntensity, b.SunIntensity), SunPitch = L(a.SunPitch, b.SunPitch),
                MoonIntensity = L(a.MoonIntensity, b.MoonIntensity), FogDensity = L(a.FogDensity, b.FogDensity),
                Glow = L(a.Glow, b.Glow), Reflections = L(a.Reflections, b.Reflections),
                Moon = L(a.Moon, b.Moon), Stars = L(a.Stars, b.Stars),
                Mist = L(a.Mist, b.Mist), Rays = L(a.Rays, b.Rays), Fireflies = L(a.Fireflies, b.Fireflies), Shine = L(a.Shine, b.Shine), Life = L(a.Life, b.Life),
                Exposure = L(a.Exposure, b.Exposure), Contrast = L(a.Contrast, b.Contrast), Saturation = L(a.Saturation, b.Saturation),
                Bloom = L(a.Bloom, b.Bloom), Split = L(a.Split, b.Split), Clouds = L(a.Clouds, b.Clouds)
            };
        }
    }
}
