using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeliveryGame.World
{
    // The last touch on the picture: color grading, a soft glow, smooth edges, and what the river mirrors.
    public sealed partial class ForestRenderer
    {
        private static readonly int RiverTop = Shader.PropertyToID("_SkyTop"), RiverLow = Shader.PropertyToID("_SkyLow"), RiverTrees = Shader.PropertyToID("_Trees"), RiverHeight = Shader.PropertyToID("_ForestWater");
        private Volume volume;
        private VolumeProfile profile;
        private ColorAdjustments grade;
        private SplitToning tones;
        private Bloom bloom;
        private Vignette corners;
        private Tonemapping film;
        internal Material River { get; set; }

        private void ShowPicture()
        {
            Shader.SetGlobalFloat(RiverHeight,settings.WaterLevel);
            if (River)
            {
                River.SetColor(RiverTop,look.Top); River.SetColor(RiverLow,look.Horizon);
                River.SetColor(RiverTrees,Color.Lerp(look.Horizon,look.Ambient*new Color(.45f,.6f,.4f),.72f));
            }
            if (!settings.Grading) return;
            if (!volume)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>(); profile.hideFlags = HideFlags.DontSave;
                film = profile.Add<Tonemapping>(); film.mode.Override(TonemappingMode.Neutral);
                grade = profile.Add<ColorAdjustments>(); tones = profile.Add<SplitToning>(); bloom = profile.Add<Bloom>(); corners = profile.Add<Vignette>();
                bloom.threshold.Override(.85f); bloom.scatter.Override(.72f); bloom.highQualityFiltering.Override(true);
                corners.intensity.Override(.2f); corners.smoothness.Override(.5f);
                var go = new GameObject("Picture") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(transform,false);
                volume = go.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 5; volume.sharedProfile = profile;
            }
            grade.postExposure.Override(look.Exposure); grade.contrast.Override(look.Contrast); grade.saturation.Override(look.Saturation);
            bloom.intensity.Override(look.Bloom);
            // Grey changes nothing. Shade leans to blue-green, light to gold.
            tones.shadows.Override(Color.Lerp(Color.grey,new Color(.36f,.52f,.58f),look.Split));
            tones.highlights.Override(Color.Lerp(Color.grey,new Color(.62f,.52f,.38f),look.Split)); tones.balance.Override(-10);
        }
        private void Develop(Camera camera)
        {
            if (!settings || !settings.Grading) return;
            var data = camera.GetUniversalAdditionalCameraData();
            if (data.renderPostProcessing) return;
            data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; data.antialiasingQuality = AntialiasingQuality.High;
        }
        private void ClosePicture()
        {
            foreach (Object o in new Object[] { volume ? volume.gameObject : null, film, grade, tones, bloom, corners, profile })
                if (o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            volume = null; profile = null;
        }
    }
}
