using System;
using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The host decides when the day began; every machine works out the time from the shared network clock.
    // Each run starts in daylight, and time only passes once the players have been placed.
    [RequireComponent(typeof(RunSession))]
    public sealed class DayNightClock : NetworkBehaviour
    {
        [Header("Length of each part, in seconds")]
        [SerializeField, Min(1)] private float day = 480;
        [SerializeField, Min(1)] private float dusk = 150;
        [SerializeField, Min(1)] private float night = 360;
        [SerializeField, Min(1)] private float dawn = 60;
        [SerializeField, Min(0)] private float messageSeconds = 6;

        private const double Waiting = -1;
        private readonly NetworkVariable<double> began = new NetworkVariable<double>(Waiting);
        private readonly NetworkVariable<double> skipped = new NetworkVariable<double>();
        private RunSession runs;
        private string message = "";
        private float messageEnd;
        private GUIStyle style;

        public DayPhase Phase { get; private set; }
        public float Progress { get; private set; }
        public bool IsNight => Phase == DayPhase.Night;
        // Raised on every machine. Host systems such as monsters can start and stop on it.
        public event Action<DayPhase> PhaseChanged;
        public double Elapsed => IsSpawned && began.Value >= 0
            ? Math.Max(0, NetworkManager.ServerTime.Time - began.Value) + skipped.Value : 0;

        private void Awake()
        {
            runs = GetComponent<RunSession>();
            runs.RunStarting += StopTime;
            runs.PlayersReleased += StartTime;
        }
        public override void OnDestroy()
        {
            if (runs != null) { runs.RunStarting -= StopTime; runs.PlayersReleased -= StartTime; }
            base.OnDestroy();
        }
        private void StopTime()
        {
            if (!IsSpawned || !IsServer) return;
            began.Value = Waiting; skipped.Value = 0;
        }
        private void StartTime() { if (IsSpawned && IsServer) began.Value = NetworkManager.ServerTime.Time; }

        // Host only. Jumps to the start of the next part of the day.
        public void SkipAhead()
        {
            if (!IsSpawned || !IsServer || began.Value < 0) return;
            Read(Elapsed, out var phase, out float progress);
            skipped.Value += (1 - progress) * Length(phase) + .01;
        }

        private float Length(DayPhase phase) =>
            phase == DayPhase.Day ? day : phase == DayPhase.Dusk ? dusk : phase == DayPhase.Night ? night : dawn;
        private void Read(double time, out DayPhase phase, out float progress)
        {
            time %= (double)day + dusk + night + dawn;
            for (phase = DayPhase.Day; phase < DayPhase.Dawn && time >= Length(phase); phase++) time -= Length(phase);
            progress = Mathf.Clamp01((float)(time / Length(phase)));
        }

        private void Update()
        {
            if (!IsSpawned || NetworkManager.ShutdownInProgress) return;
            var before = Phase;
            Read(Elapsed, out var phase, out float progress);
            Phase = phase; Progress = progress;
            (runs.Map as ISkyDisplay)?.ShowTime(Phase, Progress);
            if (Phase == before) return;
            message = Phase == DayPhase.Dusk ? "The light is fading. Night is coming." :
                Phase == DayPhase.Night ? "Night has fallen." :
                Phase == DayPhase.Dawn ? "Dawn. The night is over." : "";
            messageEnd = Time.unscaledTime + messageSeconds;
            PhaseChanged?.Invoke(Phase);
        }

        private void OnGUI()
        {
            float left = messageEnd - Time.unscaledTime;
            if (!IsSpawned || left <= 0 || message.Length == 0) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 26 };
            var old = GUI.color;
            GUI.color = new Color(.93f, .88f, .8f, Mathf.Clamp01(Mathf.Min(left, messageSeconds - left)));
            GUI.Label(new Rect(0, Screen.height * .2f, Screen.width, 44), message, style);
            GUI.color = old;
        }

        public override void OnNetworkDespawn()
        {
            Phase = DayPhase.Day; Progress = 0; message = "";
            base.OnNetworkDespawn();
        }
    }
}
