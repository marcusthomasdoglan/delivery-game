using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The sound of the forest: birds by day, crickets at night and a calm wind all the time. Every machine plays its own.
    [RequireComponent(typeof(DayNightClock), typeof(RunSession))]
    public sealed class ForestAmbience : MonoBehaviour
    {
        [SerializeField] private AudioClip birds = null, crickets = null, wind = null;
        [SerializeField, Range(0, 1)] private float birdsVolume = .5f, cricketsVolume = .45f, windVolume = .4f;
        [Tooltip("Seconds to fade in when a run starts and to fade out when it ends.")]
        [SerializeField, Min(.1f)] private float fadeSeconds = 4;

        private DayNightClock clock;
        private RunSession runs;
        private AudioSource birdsSource, cricketsSource, windSource;
        private float presence;

        // Zero by day, one at night. The birds stop before the crickets are at full strength.
        internal static float NightShare(DayPhase phase, float progress) =>
            phase == DayPhase.Night ? 1 : phase == DayPhase.Day ? 0 :
            phase == DayPhase.Dusk ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .95f, progress)) : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .9f, progress));
        internal Vector3 Volumes => birdsSource == null ? Vector3.zero : new Vector3(birdsSource.volume, cricketsSource.volume, windSource.volume);
        internal bool Playing => birdsSource != null && birdsSource.isPlaying && cricketsSource.isPlaying && windSource.isPlaying;

        private void Awake()
        {
            clock = GetComponent<DayNightClock>(); runs = GetComponent<RunSession>();
            birdsSource = Source(birds); cricketsSource = Source(crickets); windSource = Source(wind);
        }
        private AudioSource Source(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip; source.loop = true; source.playOnAwake = false; source.spatialBlend = 0; source.volume = 0; source.priority = 16;
            return source;
        }
        private void Update()
        {
            bool here = runs.IsSpawned && runs.CurrentLayout != null;
            presence = Mathf.MoveTowards(presence, here ? 1 : 0, Time.unscaledDeltaTime / fadeSeconds);
            float night = NightShare(clock.Phase, clock.Progress), t = Time.unscaledTime;
            // The wind comes and goes slowly, and nothing is ever quite steady.
            float gust = Mathf.Lerp(.55f, 1, Mathf.PerlinNoise(t * .06f, 3)), drift = Mathf.Lerp(.75f, 1, Mathf.PerlinNoise(t * .045f, 11));
            Set(birdsSource, birdsVolume * drift * Mathf.Clamp01(1 - night * 1.5f));
            Set(cricketsSource, cricketsVolume * drift * Mathf.Clamp01(night * 1.5f - .5f));
            Set(windSource, windVolume * gust * Mathf.Lerp(1, .8f, night));
        }
        private void Set(AudioSource source, float volume)
        {
            // Changes over about a second, so skipping ahead does not click.
            source.volume = Mathf.MoveTowards(source.volume, volume * presence, Time.unscaledDeltaTime * .4f);
            if (source.clip == null) return;
            if (presence > 0 && !source.isPlaying) source.Play();
            else if (presence <= 0 && source.isPlaying && source.volume <= 0) source.Stop();
        }
    }
}
