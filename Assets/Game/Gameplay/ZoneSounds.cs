using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // What the zones of the map sound like: steady rain in the swamp, and now and then steps nearby although nothing is there.
    // Every machine plays its own.
    [RequireComponent(typeof(DayNightClock), typeof(RunSession))]
    public sealed class ZoneSounds : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] private float rainVolume = .5f;
        [Tooltip("Seconds between steps and rustling that nobody made. Shorter in the dark forest, the mist and at night.")]
        [SerializeField] private Vector2 uneaseSeconds = new Vector2(45, 110);

        private AudioSource rainSource, stranger;
        private AudioLowPassFilter muffle;
        private AudioClip rain;
        private float uneaseAt, nextStep;
        private int stepsLeft;
        private Vector3 strangerWay;
        internal float RainVolume => rainSource == null ? 0 : rainSource.volume;
        internal int Strangers { get; private set; }
        private DayNightClock clock;
        private RunSession runs;

        private void Awake()
        {
            clock = GetComponent<DayNightClock>(); runs = GetComponent<RunSession>();
            rainSource = gameObject.AddComponent<AudioSource>(); rainSource.clip = rain = Rainfall();
            rainSource.loop = true; rainSource.playOnAwake = false; rainSource.spatialBlend = 0; rainSource.volume = 0; rainSource.priority = 16;
            stranger = new GameObject("Stranger").AddComponent<AudioSource>(); stranger.transform.SetParent(transform, false);
            stranger.playOnAwake = false; stranger.spatialBlend = 1; stranger.dopplerLevel = 0; stranger.minDistance = 3; stranger.maxDistance = 30; stranger.rolloffMode = AudioRolloffMode.Linear;
            muffle = stranger.gameObject.AddComponent<AudioLowPassFilter>(); muffle.cutoffFrequency = 3200;
            uneaseAt = Time.time + Random.Range(uneaseSeconds.x, uneaseSeconds.y);
        }
        private void OnDestroy() { if (rain != null) Destroy(rain); }
        // Steady rain on leaves, made of filtered noise with single drops in it, that repeats without a seam.
        private static AudioClip Rainfall()
        {
            const int rate = 32000, length = rate * 7, seam = rate; var noise = new System.Random(5); var all = new float[length + seam];
            float low = 0, lower = 0, drop = 0, tone = 0, phase = 0;
            for (int i = 0; i < all.Length; i++)
            {
                float white = (float)noise.NextDouble() * 2 - 1; low += (white - low) * .42f; lower += (low - lower) * .035f;
                if (noise.NextDouble() < .0016) { drop = .1f + .3f * (float)noise.NextDouble(); tone = 900 + 2600 * (float)noise.NextDouble(); }
                drop *= .9955f; phase += tone / rate * 2 * Mathf.PI;
                all[i] = (low - lower) * .42f + lower * .8f + Mathf.Sin(phase) * drop * .22f;
            }
            var loop = new float[length];
            for (int i = 0; i < length; i++) { float t = i / (float)seam; loop[i] = i < seam ? all[i] * Mathf.Sqrt(t) + all[length + i] * Mathf.Sqrt(1 - t) : all[i]; }
            var clip = AudioClip.Create("Rain", length, 1, rate, false); clip.SetData(loop, 0); return clip;
        }

        private void Update()
        {
            var ears = Camera.main; var layout = runs.IsSpawned ? runs.CurrentLayout : null;
            var climate = layout != null && ears != null && layout.Climate != null ? layout.Climate(ears.transform.position) : Vector3.zero;
            rainSource.volume = Mathf.MoveTowards(rainSource.volume, rainVolume * climate.y, Time.unscaledDeltaTime * .3f);
            if (rainSource.volume > 0 && !rainSource.isPlaying) rainSource.Play(); else if (rainSource.volume <= 0 && rainSource.isPlaying) rainSource.Stop();
            Unease(Mathf.Max(clock.IsNight ? .7f : 0, Mathf.Max(climate.x, climate.z)));
        }
        // Something walks a few steps through the leaves, behind the player or off to one side, and stops.
        private void Unease(float dread)
        {
            var me = runs.IsSpawned && runs.NetworkManager.LocalClient?.PlayerObject != null ? runs.NetworkManager.LocalClient.PlayerObject.GetComponent<FirstPersonPlayer>() : null;
            if (me == null || runs.CurrentLayout == null || !me.IsAlive || me.IsSeated) { stepsLeft = 0; uneaseAt = Mathf.Max(uneaseAt, Time.time + 15); return; }
            if (stepsLeft == 0)
            {
                if (Time.time < uneaseAt) return;
                uneaseAt = Time.time + Random.Range(uneaseSeconds.x, uneaseSeconds.y) * Mathf.Lerp(1, .5f, dread);
                var way = Quaternion.Euler(0, Random.Range(75f, 285f), 0) * me.transform.forward;
                stranger.transform.position = me.transform.position + way * Random.Range(7f, 12f) + Vector3.up * .3f;
                strangerWay = Quaternion.Euler(0, Random.Range(-60f, 60f), 0) * -way; stepsLeft = Random.Range(2, 6); nextStep = 0; Strangers++;
            }
            if (Time.time < nextStep) return;
            stepsLeft--; nextStep = Time.time + Random.Range(.34f, .62f); stranger.transform.position += strangerWay * .8f;
            var steps = me.GetComponent<Footsteps>(); var clip = steps != null ? steps.Recording(Random.value < .6f ? Footing.Leaves : Footing.Grass) : null; if (clip == null) return;
            stranger.pitch = Random.Range(.72f, .9f); stranger.PlayOneShot(clip, Random.Range(.6f, .95f));
        }
    }
}
