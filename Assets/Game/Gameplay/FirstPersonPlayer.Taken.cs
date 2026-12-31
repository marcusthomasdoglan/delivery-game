using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // What a player sees after being caught: first the way up, then the others until the next run.
    public sealed partial class FirstPersonPlayer
    {
        private const float DeathView = 2.5f;
        private float diedAt = -1, watchYaw, watchPitch = 18;
        private int watched;
        private float openView;
        // The teammate on screen, or null while nobody is left.
        public FirstPersonPlayer Watching { get; private set; }

        private void Taken()
        {
            if (Life == LifeStage.Grabbed)
            {
                diedAt = -1;
                var monster = NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(life.Value.By, out var obj) ? obj.GetComponent<BambooStalker>() : null;
                if (monster == null) return;
                transform.position = monster.Grip - Vector3.up * Chest; // Held by the chest.
                if (!IsOwner) return;
                // The head is dragged round to face what is up there. Leaves right in front of the eyes are left out on the way.
                var eye = playerCamera.transform; if (openView <= 0) openView = playerCamera.nearClipPlane;
                playerCamera.nearClipPlane = Mathf.Lerp(openView, .6f, Mathf.InverseLerp(2, 4, Vector3.Distance(monster.Stare, eye.position)));
                var wanted = Quaternion.LookRotation(monster.Stare - eye.position, monster.transform.forward);
                eye.rotation = Quaternion.Slerp(eye.rotation, wanted, 1 - Mathf.Exp(-5 * Time.deltaTime));
                watchYaw = transform.eulerAngles.y;
                return;
            }
            if (!IsOwner) return;
            SeeNear();
            if (diedAt < 0) { diedAt = Time.time; Watching = null; }
            if (Time.time < diedAt + DeathView) return;
            if (!MenuOpen)
            {
                var delta = look.ReadValue<Vector2>() * mouseSensitivity;
                watchYaw += delta.x; watchPitch = Mathf.Clamp(watchPitch - delta.y, -20, 75);
                if (jump.WasPressedThisFrame()) { watched++; Watching = null; }
            }
            if (Watching == null || !Watching.IsSpawned || Watching.Life == LifeStage.Dead) Watching = NextAlive();
            var center = (Watching != null ? Watching.transform.position : transform.position) + Vector3.up * 1.6f;
            var turn = Quaternion.Euler(watchPitch, watchYaw, 0); float back = 3.6f;
            foreach (var hit in Physics.SphereCastAll(center, 0.2f, turn * Vector3.back, back, ~0, QueryTriggerInteraction.Ignore))
                if (hit.distance > 0 && hit.collider.GetComponentInParent<FirstPersonPlayer>() == null) back = Mathf.Min(back, hit.distance);
            playerCamera.transform.SetPositionAndRotation(center + turn * Vector3.back * back, turn);
        }
        private void SeeNear() { if (openView > 0) { playerCamera.nearClipPlane = openView; openView = 0; } }
        private FirstPersonPlayer NextAlive()
        {
            int count = 0;
            foreach (var player in Active) if (Watchable(player)) count++;
            if (count == 0) return null;
            int skip = watched % count;
            foreach (var player in Active) if (Watchable(player) && skip-- == 0) return player;
            return null;
        }
        private bool Watchable(FirstPersonPlayer player) => player != null && player != this && player.IsSpawned &&
            player.NetworkManager == NetworkManager && player.Life != LifeStage.Dead;
    }
}
