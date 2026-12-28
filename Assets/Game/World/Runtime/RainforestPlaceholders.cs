using UnityEngine;

namespace DeliveryGame.World
{
    // Shared by runtime fallbacks and the editor asset builder. No art assets are modified.
    public static class RainforestPlaceholders
    {
        public static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.localPosition = center; go.transform.localScale = size; go.GetComponent<Renderer>().sharedMaterial = material; return go;
        }
        public static Transform Marker(string name, Transform parent, Vector3 position)
        { var t = new GameObject(name).transform; t.SetParent(parent, false); t.localPosition = position; return t; }
        public static GameObject House(Material body, Material door)
        {
            var root = new GameObject("PF_House_Placeholder"); var t = root.transform;
            Box("Floor", t, new Vector3(0, .5f, 0), new Vector3(8, .2f, 8), body);
            Box("Roof", t, new Vector3(0, 3.9f, 0), new Vector3(8.3f, .2f, 8.3f), body);
            Box("Wall_Back", t, new Vector3(0, 2.2f, -3.9f), new Vector3(8, 3.2f, .2f), body);
            Box("Wall_Left", t, new Vector3(-3.9f, 2.2f, 0), new Vector3(.2f, 3.2f, 8), body);
            Box("Wall_Right", t, new Vector3(3.9f, 2.2f, 0), new Vector3(.2f, 3.2f, 8), body);
            Box("Wall_Front_Left", t, new Vector3(-2.4f, 2.2f, 3.9f), new Vector3(3.2f, 3.2f, .2f), body);
            Box("Wall_Front_Right", t, new Vector3(2.4f, 2.2f, 3.9f), new Vector3(3.2f, 3.2f, .2f), body);
            Box("Door_Header", t, new Vector3(0, 3.4f, 3.9f), new Vector3(1.6f, .8f, .2f), door);
            Box("Door_Jamb_L", t, new Vector3(-.82f, 1.8f, 4.02f), new Vector3(.1f, 2.4f, .1f), door);
            Box("Door_Jamb_R", t, new Vector3(.82f, 1.8f, 4.02f), new Vector3(.1f, 2.4f, .1f), door);
            for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2)
                Box("Stilt", t, new Vector3(x * 3.5f, .2f, z * 3.5f), new Vector3(.3f, .4f, .3f), body);
            Box("Porch", t, new Vector3(0, .5f, 4.6f), new Vector3(3, .2f, 1.4f), body);
            for (int i = 0; i < 4; i++)
            {
                float height = .15f * (4 - i);
                Box("Stair_" + i, t, new Vector3(0, height / 2, 5.3f + i * .3f), new Vector3(2, height, .31f), body);
            }
            Marker("DeliveryPoint", t, new Vector3(0, .6f, 4.7f)); Marker("HouseSign", t, new Vector3(1.6f, 2, 4.05f));
            return root;
        }
        public static GameObject Deck(Material material)
        {
            var root = new GameObject("PF_Env_Bridge_Deck_A");
            Box("Deck", root.transform, new Vector3(0, -.15f, 2), new Vector3(6, .3f, 4), material);
            Rails(root.transform, material, false); Marker("JoinEnd", root.transform, new Vector3(0, 0, 4)); return root;
        }
        public static GameObject Ramp(Material material)
        {
            var root = new GameObject("PF_Env_Bridge_Ramp_A");
            var mesh = new Mesh { name = "RainforestRampMesh" };
            mesh.vertices = new[] { new Vector3(-3, 0, 0), new Vector3(3, 0, 0), new Vector3(-3, -.8f, 4), new Vector3(3, -.8f, 4), new Vector3(-3, -1, 0), new Vector3(3, -1, 0), new Vector3(-3, -1, 4), new Vector3(3, -1, 4) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            root.AddComponent<MeshFilter>().sharedMesh = mesh; root.AddComponent<MeshRenderer>().sharedMaterial = material;
            root.AddComponent<MeshCollider>().sharedMesh = mesh;
            Rails(root.transform, material, true); Marker("JoinEnd", root.transform, new Vector3(0, -.8f, 4)); return root;
        }
        private static void Rails(Transform parent, Material material, bool ramp)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                var rail = Box("Rail", parent, new Vector3(i * 3.2f, ramp ? .4f : .8f, 2), new Vector3(.2f, .3f, ramp ? Mathf.Sqrt(16.64f) : 4), material);
                if (ramp) rail.transform.localRotation = Quaternion.Euler(Mathf.Atan(.2f) * Mathf.Rad2Deg, 0, 0);
                for (int z = 0; z <= 4; z += 4)
                    Box("RailPost", parent, new Vector3(i * 3.2f, .4f - (ramp ? z * .2f : 0), z), new Vector3(.15f, .8f, .15f), material);
            }
        }
        public static GameObject Ford(Material material)
        {
            var root = new GameObject("PF_Env_Ford_A");
            // Markers only: no mesh/collider inside the six metre clear lane.
            for (int side = -1; side <= 1; side += 2) for (int end = -1; end <= 1; end += 2)
                Box("EdgePost", root.transform, new Vector3(side * 4.5f, .45f, end * 4), new Vector3(.2f, .9f, .2f), material);
            return root;
        }
    }
}
