using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // What the zones of the map sound like: steady rain in the swamp.
    // Every machine plays its own.
    [RequireComponent(typeof(RunSession))]
    public sealed class ZoneSounds : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] private float rainVolume = .5f;

        private AudioSource rainSource;
        private AudioClip rain;
        internal float RainVolume => rainSource == null ? 0 : rainSource.volume;
        private RunSession runs;

        private void Awake()
        {
            runs = GetComponent<RunSession>();
            rainSource = gameObject.AddComponent<AudioSource>(); rainSource.clip = rain = Rainfall();
            rainSource.loop = true; rainSource.playOnAwake = false; rainSource.spatialBlend = 0; rainSource.volume = 0; rainSource.priority = 16;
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
        }
    }
}
