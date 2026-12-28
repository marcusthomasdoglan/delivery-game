using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DeliveryGame.World
{
    // Test-scene utility only. Gameplay owns the actual network player and van.
    public sealed class RainforestFlyCamera : MonoBehaviour
    {
        public RainforestMapGenerator Generator;
        public float Speed = 12, LookSensitivity = .12f;
        private bool positioned;
        private float yaw, pitch;
        private void Update()
        {
            if (!positioned && Generator != null && Generator.CurrentLayout != null)
            {
                var pose = Generator.CurrentLayout.PlayerSpawn;
                transform.SetPositionAndRotation(new Vector3(pose.position.x, Generator.Dressing.Ground(pose.position) + Generator.Settings.CameraHeight, pose.position.z), pose.rotation);
                yaw = transform.eulerAngles.y; pitch = 0; positioned = true;
            }
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current; var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;
            bool look = mouse.rightButton.isPressed;
            Vector2 delta = mouse.delta.ReadValue();
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float z = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            float y = (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
            bool fast = keyboard.leftShiftKey.isPressed;
#else
            bool look = Input.GetMouseButton(1); Vector2 delta = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10;
            float x = Input.GetAxisRaw("Horizontal"), z = Input.GetAxisRaw("Vertical"), y = (Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0); bool fast = Input.GetKey(KeyCode.LeftShift);
#endif
            if (look) { yaw += delta.x * LookSensitivity; pitch = Mathf.Clamp(pitch - delta.y * LookSensitivity, -85, 85); transform.rotation = Quaternion.Euler(pitch, yaw, 0); }
            transform.position += (transform.right * x + transform.forward * z + Vector3.up * y) * (Speed * (fast ? 3 : 1) * Time.deltaTime);
        }
    }
}
