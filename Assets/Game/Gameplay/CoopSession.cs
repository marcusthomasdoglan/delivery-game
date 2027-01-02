using System.Collections.Generic;
using System.Net;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    public sealed class CoopSession : MonoBehaviour
    {
        private const int Capacity = 4;
        [SerializeField] private NetworkManager manager;
        [SerializeField] private UnityTransport transport;
        [SerializeField] private RunSession runs;
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private Camera lobbyCamera;
        [SerializeField] private ushort port = 7777;
        private readonly Dictionary<ulong, int> slots = new Dictionary<ulong, int>();
        private string address = "127.0.0.1";
        private string status = "Host a session or join an IP address.";
        private bool starting;

        private void Awake()
        {
            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientConnectedCallback += Connected;
            manager.OnClientDisconnectCallback += Disconnected;
            manager.OnServerStopped += ServerStopped;
            manager.OnClientStopped += ClientStopped;
            manager.OnTransportFailure += TransportFailed;
        }

        private void Approve(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            // Reserve during approval, not connection: simultaneous joins must count too.
            int slot = -1;
            for (int i = 0; i < Capacity; i++)
                if (!slots.ContainsValue(i)) { slot = i; break; }
            response.Approved = slot >= 0;
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Reason = slot < 0 ? "Session is full (4 players maximum)." : string.Empty;
            if (slot >= 0) slots[request.ClientNetworkId] = slot;
        }

        private void Connected(ulong clientId)
        {
            if (manager.IsServer && slots.TryGetValue(clientId, out int slot))
            {
                var player = Instantiate(playerPrefab);
                player.GetComponent<FirstPersonPlayer>().Slot.Value = slot;
                player.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
            }
            if (clientId == manager.LocalClientId)
            {
                starting = false;
                status = "Connected. Escape opens the session panel.";
            }
        }

        private void Disconnected(ulong clientId)
        {
            slots.Remove(clientId);
            if (clientId != manager.LocalClientId) return;
            starting = false;
            status = string.IsNullOrEmpty(manager.DisconnectReason) ? "Disconnected." : manager.DisconnectReason;
            UnlockCursor();
        }

        private void ServerStopped(bool wasHost) { slots.Clear(); starting = false; UnlockCursor(); }
        private void ClientStopped(bool wasHost) { starting = false; UnlockCursor(); }
        private void TransportFailed() { status = "Transport failed. Check the address and port, then retry."; starting = false; }
        private static void UnlockCursor() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

        private FirstPersonPlayer LocalPlayer => manager.LocalClient?.PlayerObject != null
            ? manager.LocalClient.PlayerObject.GetComponent<FirstPersonPlayer>() : null;

        private void Update()
        {
            bool lobby = LocalPlayer == null;
            lobbyCamera.enabled = lobby;
            lobbyCamera.GetComponent<AudioListener>().enabled = lobby;
        }

        private void StartSession(bool host)
        {
            if (!host && !IPAddress.TryParse(address.Trim(), out _))
            { status = "Enter a valid IPv4 or IPv6 address."; return; }
            slots.Clear();
            transport.SetConnectionData(host ? "127.0.0.1" : address.Trim(), port, "0.0.0.0");
            starting = true;
            status = host ? "Starting host..." : "Connecting...";
            bool success = host ? manager.StartHost() : manager.StartClient();
            if (!success) { starting = false; status = "Unable to start session. Check the Unity log."; }
        }

        private void OnGUI()
        {
            var player = LocalPlayer;
            if (player != null && !player.MenuOpen)
            {
                GUI.Label(new Rect(16, 16, 360, 30), $"Stamina: {player.StaminaFraction:P0}    Esc: session menu");
                var wallet = CrewWallet.Find(manager);
                GUI.Label(new Rect(16, 36, 360, 30), wallet != null ? $"Crew money: ${wallet.Money}    Q: light" : "Q: light");
                var address = player.GetComponent<PlayerInteraction>()?.HeldPackageHouseLabel;
                if (!string.IsNullOrEmpty(address)) GUI.Label(new Rect(16, 56, 360, 30), $"Deliver to #{address}");
                GUI.Label(new Rect(Screen.width / 2f - 4, Screen.height / 2f - 12, 20, 24), "+");
                return;
            }
            GUILayout.BeginArea(new Rect(20, 20, 360, 420), "Co-op delivery test", GUI.skin.window);
            GUILayout.Label(status);
            bool active = manager.IsListening || starting || manager.ShutdownInProgress;
            GUI.enabled = !active;
            GUILayout.Label($"Host IP (UDP {port})");
            address = GUILayout.TextField(address, 64);
            if (GUILayout.Button("Host")) StartSession(true);
            if (GUILayout.Button("Join")) StartSession(false);
            GUI.enabled = active && !manager.ShutdownInProgress;
            if (manager.IsHost && GUILayout.Button("New Run")) runs.StartNewRun();
            var clock = runs != null ? runs.GetComponent<DayNightClock>() : null;
            if (clock != null && manager.IsHost && GUILayout.Button($"It is {clock.Phase.ToString().ToLower()}. Skip ahead")) clock.SkipAhead();
            var torch = player != null ? player.GetComponent<HandLight>() : null;
            if (torch != null && manager.IsHost && GUILayout.Button($"Test: lights level {torch.Level + 1} of {torch.LevelCount}. Change"))
            {
                int next = (torch.Level + 1) % Mathf.Max(1, torch.LevelCount);
                foreach (var other in FirstPersonPlayer.Active)
                    if (other.NetworkManager == manager) other.GetComponent<HandLight>().SetLevel(next);
            }
            if (GUILayout.Button("Leave"))
            {
                manager.Shutdown();
                starting = false;
                status = "Left session.";
                UnlockCursor();
            }
            GUI.enabled = true;
            if (player != null && GUILayout.Button("Resume")) player.SetMenu(false);
            if (manager.IsServer) GUILayout.Label($"Players: {manager.ConnectedClientsIds.Count}/{Capacity}");
            GUILayout.Label("WASD: move | Mouse: look | Space: jump\nShift: sprint | Ctrl: crouch | Esc: menu\nE: pick up, load, deliver | G: put down | F: boat in / out\nQ: light on / off | B: buy a better light at the boat");
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            if (manager == null) return;
            manager.ConnectionApprovalCallback = null;
            manager.OnClientConnectedCallback -= Connected;
            manager.OnClientDisconnectCallback -= Disconnected;
            manager.OnServerStopped -= ServerStopped;
            manager.OnClientStopped -= ClientStopped;
            manager.OnTransportFailure -= TransportFailed;
        }
    }
}
