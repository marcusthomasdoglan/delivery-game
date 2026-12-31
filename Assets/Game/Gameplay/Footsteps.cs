using System;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The sound of every step, in time with the feet of the courier and depending on what is under them.
    // Every copy of the game works this out by itself from where the players are, so it costs no network traffic.
    [RequireComponent(typeof(FirstPersonPlayer))]
    public sealed class Footsteps : MonoBehaviour
    {
        [Serializable]
        public sealed class Surface
        {
            public Footing Ground;
            [Range(0, 1)] public float Volume = 1;
            public AudioClip[] Clips = new AudioClip[0];
        }
        [SerializeField] private Surface[] surfaces = new Surface[0];
        [SerializeField, Range(0, 1)] private float crouchVolume = .25f, walkVolume = .6f, runVolume = .9f, landVolume = 1;
        [Tooltip("Your own steps, compared with those of someone right beside you.")]
        [SerializeField, Range(0, 1)] private float ownVolume = .85f;
        [Tooltip("The other players are heard up to this far away.")]
        [SerializeField, Min(2)] private float hearingDistance = 28;
        [Tooltip("The courier takes many tiny steps. Sounds never follow each other faster than this, so running is every second step.")]
        [SerializeField, Range(.1f, .6f)] private float shortestGap = .3f;
        [SerializeField, Min(.3f)] private float swimGap = .95f;

        // When the left foot comes down in the walk and run clips; the right one follows half a cycle later.
        private const float TouchDown = .27f, SwimDepth = .67f;
        private readonly RaycastHit[] below = new RaycastHit[12];
        private readonly AudioSource[] voices = new AudioSource[3];
        private FirstPersonPlayer player;
        private CourierAnimator courier;
        private Animator animator;
        private RunSession runs;
        private Transform feet;
        private Vector3 last;
        private float airborne, lastStep;
        private int voice, foot, clip = -1;

        // For the play tests: who stepped on what, how loud, and whether it was a landing.
        internal static event Action<Footsteps, Footing, float, bool> Stepped;
        internal bool Sounding { get { foreach (var v in voices) if (v != null && v.isPlaying) return true; return false; } }
        internal AudioClip LastClip => voices[voice] != null ? voices[voice].clip : null;

        private void Awake()
        {
            player = GetComponent<FirstPersonPlayer>();
            courier = GetComponentInChildren<CourierAnimator>(true);
            if (courier != null) animator = courier.GetComponent<Animator>();
            feet = new GameObject("Feet").transform; feet.SetParent(transform, false); feet.localPosition = Vector3.up * .05f;
            // Loud right beside someone, and gone at the hearing distance.
            var fade = new AnimationCurve(new Keyframe(0, 1), new Keyframe(.06f, .9f), new Keyframe(.2f, .4f), new Keyframe(.5f, .1f), new Keyframe(1, 0));
            for (int i = 0; i < voices.Length; i++)
            {
                var v = voices[i] = feet.gameObject.AddComponent<AudioSource>();
                v.playOnAwake = false; v.dopplerLevel = 0; v.rolloffMode = AudioRolloffMode.Custom; v.maxDistance = hearingDistance;
                v.SetCustomCurve(AudioSourceCurveType.CustomRolloff, fade);
            }
        }
        private void OnEnable() { last = transform.position; airborne = 0; }

        // After the courier has its new speed.
        private void LateUpdate()
        {
            var at = transform.position; float moved = (at - last).magnitude; last = at;
            if (runs == null) runs = GameplaySceneObjects.First<RunSession>();
            var layout = runs != null ? runs.CurrentLayout : null;
            if (!player.IsSpawned || !player.IsAlive || player.IsSeated || layout == null || animator == null || moved > 3) { airborne = 0; foot = Foot(); return; }

            bool wet = layout.WaterAt(at, out float level) && at.y < level - .04f || layout.PoolAt(at, out level), swims = wet && at.y < level - SwimDepth;
            var ground = Footing.Water; bool stands = wet || Under(at, layout, out ground);
            if (!stands) { airborne += Time.deltaTime; foot = Foot(); return; }
            if (airborne > .22f)
            {
                airborne = 0; foot = Foot();
                Play(ground, landVolume, .9f, true);
                return;
            }
            airborne = 0;
            float speed = courier.Speed, since = Time.time - lastStep;
            if (swims)
            {
                foot = Foot();
                if (speed > .5f && since > swimGap) Play(Footing.Water, walkVolume * .7f, .85f, false);
                return;
            }
            int now = Foot(); if (now == foot) return;
            foot = now;
            if (speed < .5f || since < shortestGap) return;
            // Sneaking is 2 m/s, walking 4 and running 7.
            float loud = speed < 4 ? Mathf.Lerp(crouchVolume, walkVolume, Mathf.InverseLerp(2.2f, 3.6f, speed)) : Mathf.Lerp(walkVolume, runVolume, Mathf.InverseLerp(4.4f, 6.5f, speed));
            Play(ground, loud, 1, false);
        }
        // Counts touchdowns; walking backwards it counts down.
        private int Foot() => animator == null || !animator.isActiveAndEnabled ? 0 : Mathf.FloorToInt((animator.GetCurrentAnimatorStateInfo(0).normalizedTime - TouchDown) * 2);

        private bool Under(Vector3 at, MapLayout layout, out Footing ground)
        {
            ground = Footing.Grass;
            int count = Physics.SphereCastNonAlloc(at + Vector3.up * .6f, .2f, Vector3.down, below, .58f, ~0, QueryTriggerInteraction.Ignore);
            Collider top = null; float high = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = below[i];
                if (hit.distance <= 0 || hit.point.y <= high || hit.collider.transform.IsChildOf(transform)) continue;
                high = hit.point.y; top = hit.collider;
            }
            if (top == null) return false;
            if (top is TerrainCollider) ground = layout.GroundAt != null ? layout.GroundAt(at) : Footing.Grass;
            else ground = top.name.Contains("Stone") || top.name.Contains("Rock") ? Footing.Stone : Footing.Wood;
            return true;
        }

        // For sounds that nobody made.
        internal AudioClip Recording(Footing ground)
        {
            foreach (var s in surfaces) if (s.Ground == ground && s.Clips.Length > 0) return s.Clips[UnityEngine.Random.Range(0, s.Clips.Length)];
            return null;
        }

        private void Play(Footing ground, float loud, float pitch, bool landed)
        {
            lastStep = Time.time;
            Surface surface = null; foreach (var s in surfaces) if (s.Ground == ground) surface = s;
            if (surface != null && surface.Clips.Length > 0)
            {
                // Never the same recording twice in a row, and never quite the same pitch.
                int n = surface.Clips.Length, next = UnityEngine.Random.Range(0, n); if (next == clip && n > 1) next = (next + 1) % n; clip = next;
                voice = (voice + 1) % voices.Length; var v = voices[voice]; bool mine = player.IsOwner;
                v.spatialBlend = mine ? 0 : 1; v.panStereo = mine ? (voice % 2 == 0 ? .1f : -.1f) : 0;
                v.clip = surface.Clips[next]; v.pitch = pitch * UnityEngine.Random.Range(.93f, 1.07f);
                v.volume = loud * surface.Volume * (mine ? ownVolume : 1) * UnityEngine.Random.Range(.85f, 1);
                v.Play();
            }
            if (runs != null && runs.CurrentLayout != null) runs.CurrentLayout.Disturb?.Invoke(transform.position, loud);
            Stepped?.Invoke(this, ground, loud, landed);
        }
    }
}
