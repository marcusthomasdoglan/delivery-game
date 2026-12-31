using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The sound of the forest: birds by day, crickets at night and a calm wind all the time. Every machine plays its own.
    // Close to a monster everything goes quiet, even while it still hides. No bird sings in
    // the dark forest, the swamp and the mist. ZoneSounds.cs adds the rain.
    [RequireComponent(typeof(DayNightClock), typeof(RunSession))]
    public sealed class ForestAmbience : MonoBehaviour
    {
        [SerializeField] private AudioClip birds = null, crickets = null, wind = null;
        [SerializeField, Range(0, 1)] private float birdsVolume = .5f, cricketsVolume = .45f, windVolume = .4f;
        [Tooltip("Seconds to fade in when a run starts and to fade out when it ends.")]
        [SerializeField, Min(.1f)] private float fadeSeconds = 4;

        [Tooltip("The forest starts to go quiet this far from a monster, and is silent at the second distance.")]
        [SerializeField, Min(0)] private float hushFrom = 30, hushFull = 16;
        [Tooltip("Seconds to fall silent and to come back to life.")]
        [SerializeField, Min(.1f)] private float hushSeconds = 1.5f, returnSeconds = 7;

        private float hush;
        private HedgegrinAmbush hedgegrin;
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
            clock = GetComponent<DayNightClock>(); runs = GetComponent<RunSession>(); hedgegrin = GetComponent<HedgegrinAmbush>();
            birdsSource = Source(birds); cricketsSource = Source(crickets); windSource = Source(wind);
        }
        private AudioSource Source(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip; source.loop = true; source.playOnAwake = false; source.spatialBlend = 0; source.volume = 0; source.priority = 16;
            return source;
        }
        // How quiet the forest is around someone's ears: 0 is alive, 1 is dead silent.
        internal float QuietAt(Vector3 ears)
        {
            float near = float.MaxValue;
            foreach (var one in BambooStalker.Active)
                if (one != null && one.NetworkManager == runs.NetworkManager) near = Mathf.Min(near, Flat(one.transform.position, ears));
            if (hedgegrin != null && hedgegrin.Lair is Vector3 lair) near = Mathf.Min(near, Flat(lair, ears));
            return Mathf.InverseLerp(hushFrom, hushFull, near);
        }
        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        private void Update()
        {
            var ears = Camera.main;
            float quiet = ears != null && runs.IsSpawned && runs.CurrentLayout != null ? QuietAt(ears.transform.position) : 0;
            hush = Mathf.MoveTowards(hush, quiet, Time.unscaledDeltaTime / (quiet > hush ? hushSeconds : returnSeconds));
            bool here = runs.IsSpawned && runs.CurrentLayout != null;
            presence = Mathf.MoveTowards(presence, here ? 1 : 0, Time.unscaledDeltaTime / fadeSeconds);
            float night = NightShare(clock.Phase, clock.Progress), t = Time.unscaledTime;
            // The wind comes and goes slowly, and nothing is ever quite steady.
            float gust = Mathf.Lerp(.55f, 1, Mathf.PerlinNoise(t * .06f, 3)), drift = Mathf.Lerp(.75f, 1, Mathf.PerlinNoise(t * .045f, 11));
            var climate = here && ears != null && runs.CurrentLayout.Climate != null ? runs.CurrentLayout.Climate(ears.transform.position) : Vector3.zero;
            float gloom = 1 - .92f * Mathf.Max(climate.x, Mathf.Max(climate.y * .9f, climate.z * .85f));
            Set(birdsSource, birdsVolume * drift * gloom * Mathf.Clamp01(1 - night * 1.5f));
            Set(cricketsSource, cricketsVolume * drift * Mathf.Clamp01(night * 1.5f - .5f));
            Set(windSource, windVolume * gust * Mathf.Lerp(1, .8f, night));
        }
        private void Set(AudioSource source, float volume)
        {
            // Changes over about a second, so skipping ahead does not click.
            source.volume = Mathf.MoveTowards(source.volume, volume * presence * (1 - hush), Time.unscaledDeltaTime * .4f);
            if (source.clip == null) return;
            if (presence > 0 && !source.isPlaying) source.Play();
            else if (presence <= 0 && source.isPlaying && source.volume <= 0) source.Stop();
        }
    }
}
