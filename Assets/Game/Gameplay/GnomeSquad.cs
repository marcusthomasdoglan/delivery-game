using DeliveryGame.World;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Static local scenery. Every peer uses the same clearing and formation.
    public sealed class GnomeSquad : MonoBehaviour, IMapDressingStage
    {
        public Camera LobbyCamera;
        public GameObject[] Members;
        public static readonly string[] Names =
            { "Elder", "Grudge", "Pudding", "Bramble", "Hook", "Whisker", "Wink", "Frost" };

        // X across the clearing, Y behind the leader. Stagger heads between shoulders.
        private static readonly Vector2[] Slots =
        {
            new(0, 0), new(-.59f, .28f), new(.59f, .25f),
            new(-1.18f, .65f), new(-.33f, .85f), new(.35f, .91f),
            new(1.2f, .66f), new(-.95f, 1.18f)
        };

        public void Dress(RainforestLayoutData data)
        {
            var spawn = data.PlayerSpawn;
            var forward = spawn.rotation * Vector3.forward;
            var right = spawn.rotation * Vector3.right;
            var center = data.StartCenter + forward; // The middle of the small gap that ForestDressing leaves open.
            var terrain = data.Terrain;
            float Ground(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;
            center.y = Ground(center);
            var group = new GameObject("Gnome Squad").transform;
            group.SetParent(terrain.transform.parent, false);
            group.SetPositionAndRotation(center, spawn.rotation);
            var eye = center - forward * 2.95f + Vector3.up * .72f;
            for (int i = 0; i < Slots.Length; i++)
            {
                var point = center + right * Slots[i].x + forward * Slots[i].y;
                point.y = Ground(point);
                var look = Quaternion.LookRotation(Vector3.ProjectOnPlane(eye - point, Vector3.up));
                Instantiate(Members[i], point, look, group);
            }

            // A warm pool of light keeps faces readable under the moonlit canopy.
            var light = new GameObject("Clearing light").AddComponent<Light>();
            light.transform.SetParent(group, false);
            light.transform.localPosition = new Vector3(-.65f, 1.45f, -1.5f);
            light.type = LightType.Point;
            light.color = new Color(1, .8f, .56f);
            light.range = 5;
            light.intensity = 5;
            if (LobbyCamera)
            {
                LobbyCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(center + Vector3.up * .43f + forward * .48f - eye));
                LobbyCamera.fieldOfView = 35;
            }
        }
    }
}
