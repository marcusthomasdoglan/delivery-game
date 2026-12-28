using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World.EditorTools
{
    public static class RainforestPreviews
    {
        public static void TopDown(RainforestMapGenerator generator, string path)
        {
            var data = generator.LayoutData; const int n = 1000; var pixels = new Color32[n * n];
            Color ground = generator.Settings.GroundColor, track = generator.Settings.TrackColor;
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                var mask = data.MaskAt(new Vector3(x / (float)n * data.MapSize.x, 0, z / (float)n * data.MapSize.y));
                Color color = ground;
                if ((mask & LayoutMask.Boundary) != 0) color *= 1.5f;
                if ((mask & LayoutMask.Track) != 0) color = track;
                if ((mask & LayoutMask.Water) != 0) color = new Color(.12f, .35f, .42f);
                pixels[z * n + x] = color;
            }
            Vector2 Pixel(Vector3 p) => new Vector2(p.x / data.MapSize.x * (n - 1), p.z / data.MapSize.y * (n - 1));
            void Line(Vector3 a, Vector3 b, Color color, int width)
            {
                Vector2 from = Pixel(a), to = Pixel(b); int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to)));
                for (int i = 0; i <= count; i++)
                { var q = Vector2.Lerp(from, to, i / (float)count); for (int dz = -width; dz <= width; dz++) for (int dx = -width; dx <= width; dx++) { int x = Mathf.RoundToInt(q.x) + dx, z = Mathf.RoundToInt(q.y) + dz; if (x >= 0 && z >= 0 && x < n && z < n) pixels[z * n + x] = color; } }
            }
            foreach (var route in data.VanRoutes) for (int i = 1; i < route.Points.Count; i++) Line(route.Points[i - 1], route.Points[i], new Color(.8f, .65f, .2f), 0);
            foreach (var h in data.HousePads)
            {
                var right = Quaternion.Euler(0, h.Yaw, 0) * Vector3.right * 4; var forward = h.Forward * 4;
                Line(h.Center - right - forward, h.Center + right - forward, Color.white, 2); Line(h.Center + right - forward, h.Center + right + forward, Color.white, 2);
                Line(h.Center + right + forward, h.Center - right + forward, Color.white, 2); Line(h.Center - right + forward, h.Center - right - forward, Color.white, 2);
                Line(h.Center, h.Center + h.Forward * 10, Color.red, 1);
            }
            foreach (var c in data.Crossings) Line(c.Center - c.Rotation * Vector3.forward * c.Length / 2, c.Center + c.Rotation * Vector3.forward * c.Length / 2, c.Type == CrossingType.Bridge ? Color.gray : Color.cyan, 3);
            Line(data.StartCenter - Vector3.right * 8, data.StartCenter + Vector3.right * 8, Color.green, 2); Line(data.StartCenter - Vector3.forward * 8, data.StartCenter + Vector3.forward * 8, Color.green, 2);
            var texture = new Texture2D(n, n, TextureFormat.RGB24, false); texture.SetPixels32(pixels); texture.Apply();
            try { File.WriteAllBytes(path, texture.EncodeToPNG()); } finally { Object.DestroyImmediate(texture); }
        }
        public static void Ground(RainforestMapGenerator generator, string path)
        {
            var go = new GameObject("RainforestPreviewCamera"); var camera = go.AddComponent<Camera>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, generator.gameObject.scene);
            camera.scene = generator.gameObject.scene;
            var light = new GameObject("RainforestPreviewLight").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.5f; light.transform.rotation = Quaternion.Euler(45, -30, 0);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(light.gameObject, generator.gameObject.scene);
            var target = new RenderTexture(1280, 720, 24); var previous = RenderTexture.active;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                var pose = generator.CurrentLayout.PlayerSpawn; camera.transform.SetPositionAndRotation(pose.position + Vector3.up * generator.Settings.CameraHeight, pose.rotation);
                camera.nearClipPlane = .1f; camera.farClipPlane = 700; camera.backgroundColor = new Color(.3f, .35f, .4f); camera.clearFlags = CameraClearFlags.SolidColor;
                target.Create(); camera.targetTexture = target;
                if (GraphicsSettings.currentRenderPipeline != null) RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                else camera.Render();
                RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; camera.targetTexture = null; target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(image); Object.DestroyImmediate(go); Object.DestroyImmediate(light.gameObject); }
        }
    }
}
