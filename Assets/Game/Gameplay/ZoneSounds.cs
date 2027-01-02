using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // What the zones of the map sound like: steady rain in the swamp.
    // Every machine plays its own.
    [RequireComponent(typeof(RunSession))]
    public sealed class ZoneSounds : MonoBehaviour
    {
        [SerializeField] private AudioClip rain = null;
        [SerializeField, Range(0, 1)] private float rainVolume = .10f;
        private const float FadeSeconds = 2f;

        private AudioSource rainSource;
        internal float RainVolume => rainSource != null && rainSource.isPlaying ? rainSource.volume : 0;
        private RunSession runs;

        private void Awake()
        {
            runs = GetComponent<RunSession>();
            rainSource = gameObject.AddComponent<AudioSource>(); rainSource.clip = rain;
            rainSource.loop = true; rainSource.playOnAwake = false; rainSource.spatialBlend = 0; rainSource.volume = 0; rainSource.priority = 16;
        }
        private void Update()
        {
            var ears = Camera.main; var layout = runs.IsSpawned ? runs.CurrentLayout : null;
            var climate = layout != null && ears != null && layout.Climate != null ? layout.Climate(ears.transform.position) : Vector3.zero;
            rainSource.volume = Mathf.MoveTowards(rainSource.volume, rainVolume * climate.y, Time.unscaledDeltaTime * Mathf.Max(.01f, rainVolume) / FadeSeconds);
            if (rain && rainSource.volume > 0 && !rainSource.isPlaying) rainSource.Play(); else if (rainSource.volume <= 0 && rainSource.isPlaying) rainSource.Stop();
        }
    }
}
