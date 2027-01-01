using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The host brings the monsters into each run and starts a new one when nobody is left.
    // Everyone sees their own message about being caught.
    [RequireComponent(typeof(RunSession))]
    public sealed class MonsterDirector : MonoBehaviour
    {
        [SerializeField] private BambooStalker stalkerPrefab = null;
        [SerializeField, Min(0)] private int byDay = 3;
        [Tooltip("From nightfall on.")]
        [SerializeField, Min(0)] private int atNight = 5;
        [Tooltip("They start at least this far from every player and from where the run begins.")]
        [SerializeField, Min(0)] private float startDistance = 60;
        [SerializeField, Min(0)] private float restartSeconds = 10;
        private readonly List<BambooStalker> spawned = new List<BambooStalker>();
        private RunSession runs;
        private DayNightClock clock;
        private bool running;
        private float everyoneGoneAt = -1;
        private GUIStyle style;
        internal IReadOnlyList<BambooStalker> Spawned => spawned;

        // For the test robots.
        internal void Limit(int day, int night) { byDay = day; atNight = night; }

        private void Awake()
        {
            runs = GetComponent<RunSession>(); clock = GetComponent<DayNightClock>();
            runs.RunStarting += Clear; runs.PlayersReleased += Begin;
        }
        private void OnDestroy() { if (runs != null) { runs.RunStarting -= Clear; runs.PlayersReleased -= Begin; } }
        private void Begin() => running = true;
        private void Clear()
        {
            running = false; everyoneGoneAt = -1;
            if (runs.IsServer) foreach (var one in spawned) if (one != null && one.IsSpawned) one.NetworkObject.Despawn();
            spawned.Clear();
        }

        private void Update()
        {
            if (!runs.IsSpawned) { running = false; everyoneGoneAt = -1; spawned.Clear(); return; }
            bool gone = runs.CurrentLayout != null && EveryoneGone();
            if (!gone) everyoneGoneAt = -1;
            else if (everyoneGoneAt < 0) everyoneGoneAt = Time.unscaledTime;
            if (!runs.IsServer || !running || runs.CurrentLayout == null) return;
            if (gone && Time.unscaledTime > everyoneGoneAt + restartSeconds) { running = false; runs.StartNewRun(); return; }
            int wanted = clock != null && clock.IsNight ? atNight : byDay;
            if (stalkerPrefab != null && spawned.Count < wanted) Spawn();
        }
        private bool EveryoneGone()
        {
            int all = 0;
            foreach (var player in FirstPersonPlayer.Active)
            {
                if (player == null || !player.IsSpawned || player.NetworkManager != runs.NetworkManager) continue;
                if (player.Life != FirstPersonPlayer.LifeStage.Dead) return false;
                all++;
            }
            return all > 0;
        }
        private void Spawn()
        {
            var options = new List<Pose>();
            foreach (var spot in runs.CurrentLayout.AmbushSpots)
            {
                bool free = Vector3.Distance(runs.CurrentLayout.ArrivesByRiver ? runs.CurrentLayout.BoatSpawn.position : runs.CurrentLayout.PlayerSpawn.position, spot.position) > startDistance;
                foreach (var player in FirstPersonPlayer.Active)
                    if (player != null && player.NetworkManager == runs.NetworkManager) free &= Vector3.Distance(player.transform.position, spot.position) > startDistance;
                foreach (var other in spawned) free &= other == null || Vector3.Distance(other.transform.position, spot.position) > 90;
                if (free) options.Add(spot);
            }
            if (options.Count == 0) return; // Tries again while the players move about.
            var at = options[Random.Range(0, options.Count)];
            var one = Instantiate(stalkerPrefab, at.position, at.rotation);
            one.NetworkObject.Spawn();
            spawned.Add(one);
        }

        private void OnGUI()
        {
            var me = runs.IsSpawned && runs.NetworkManager.LocalClient?.PlayerObject != null ? runs.NetworkManager.LocalClient.PlayerObject.GetComponent<FirstPersonPlayer>() : null;
            if (me == null || me.Life != FirstPersonPlayer.LifeStage.Dead) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 26 };
            string text = everyoneGoneAt >= 0 ? $"Nobody made it. A new run starts in {Mathf.Max(0, Mathf.CeilToInt(everyoneGoneAt + restartSeconds - Time.unscaledTime))}." :
                (me.Cause == FirstPersonPlayer.DeathCause.Drowned ? "The river took you." : "It got you.") + (me.Watching != null ? " You are back in the next run.\nSpace: watch someone else" : "");
            var old = GUI.color; GUI.color = new Color(.93f, .88f, .8f);
            GUI.Label(new Rect(0, Screen.height * .12f, Screen.width, 80), text, style);
            GUI.color = old;
        }
    }
}
