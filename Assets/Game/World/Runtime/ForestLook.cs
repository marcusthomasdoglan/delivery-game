using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace DeliveryGame.World
{
    // Hands the photo surfaces and the light of the day to every forest shader, and draws the haze and the sun shafts.
    internal sealed class ForestLook
    {
        private static readonly string[] Photos = { "Bark", "Mud", "Stone", "Planks" }, Slots = { "_ForestBark", "_ForestMud", "_ForestStone", "_ForestPlank" };
        private static readonly int Top = Shader.PropertyToID("_ForestTop"), Low = Shader.PropertyToID("_ForestLow"), Glow = Shader.PropertyToID("_ForestGlow"),
            Sun = Shader.PropertyToID("_ForestSun"), Shafts = Shader.PropertyToID("_ForestShafts");
        private const float ShaftReach = 48; // Shadows end at 50 m, see PC_RPAsset.
        private readonly Texture2D[] photos = new Texture2D[8]; // Kept here so that Unity never unloads them.
        private Texture3D grain;
        private Material haze;
        private HazePass pass;

        internal ForestLook()
        {
            for (int i = 0; i < 4; i++)
            {
                photos[i] = Resources.Load<Texture2D>("Surfaces/T_" + Photos[i]); photos[i+4] = Resources.Load<Texture2D>("Surfaces/T_" + Photos[i] + "_Normal");
                if (photos[i]) Shader.SetGlobalTexture(Slots[i],photos[i]);
                if (photos[i+4]) Shader.SetGlobalTexture(Slots[i] + "N",photos[i+4]);
            }
            // Plain random numbers. Its smaller versions average out to grey.
            const int n = 64; var dots = new Color32[n*n*n]; uint x = 2463534242;
            for (int i = 0; i < dots.Length; i++) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; dots[i] = new Color32((byte)x,(byte)(x >> 8),(byte)(x >> 16),(byte)(x >> 24)); }
            grain = new Texture3D(n,n,n,TextureFormat.RGBA32,true) { name = "Forest grain", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            grain.SetPixels32(dots); grain.Apply(true,true); Shader.SetGlobalTexture("_ForestGrain",grain);
            var shader = Resources.Load<Shader>("ForestHaze");
            if (!shader || !shader.isSupported) return;
            haze = new Material(shader) { hideFlags = HideFlags.DontSave }; pass = new HazePass(haze);
            RenderPipelineManager.beginCameraRendering += Begin;
        }
        internal void Show(SkyLook look, Vector3 sun, Vector3 moon)
        {
            Shader.SetGlobalVector("_ForestShine",look.Sun * Mathf.Clamp01(look.SunIntensity)); Shader.SetGlobalVector("_ForestMoon",new Vector4(moon.x,moon.y,moon.z,look.Moon));
            // Low and Glow are light as it is, not colors to be converted: the sky shows these very numbers. Only Top is a color.
            Shader.SetGlobalVector(Top,Color.Lerp(look.Top.linear,look.Haze,.65f*look.Clouds)); Shader.SetGlobalVector(Low,look.Horizon); Shader.SetGlobalVector(Glow,look.Haze);
            // Far trees are dark shapes against the night sky, and nearly as light as the sky by day or in thick mist.
            float melt = Mathf.Lerp(.42f,.8f,Mathf.Max(look.Ambient.grayscale,(look.FogDensity-.04f)/.04f));
            Shader.SetGlobalVector(Sun,new Vector4(sun.x,sun.y,sun.z,look.Reflections)); Shader.SetGlobalVector(Shafts,new Vector4(look.Rays,ShaftReach,look.Mist,melt));
        }
        private void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView || camera.orthographic) return;
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }
        internal void Close()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            foreach (Object o in new Object[] { grain, haze }) if (o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
        }

        private sealed class HazePass : ScriptableRenderPass
        {
            private static readonly int Map = Shader.PropertyToID("_ForestShaftMap"), Size = Shader.PropertyToID("_ShaftSize");
            private readonly Material material;
            private sealed class Data { internal Material Material; internal TextureHandle Shafts; internal Vector4 Size; }
            internal HazePass(Material m) { material = m; renderPassEvent = RenderPassEvent.AfterRenderingTransparents; ConfigureInput(ScriptableRenderPassInput.Depth); }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>(); var camera = frame.Get<UniversalCameraData>();
                var picture = camera.cameraTargetDescriptor; int w = Mathf.Max(1,picture.width/2), h = Mathf.Max(1,picture.height/2);
                var half = new TextureDesc(w,h) { name = "Forest shafts", colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_SFloat, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var shafts = graph.CreateTexture(half);
                using (var build = graph.AddRasterRenderPass<Data>("Forest shafts",out var data))
                {
                    data.Material = material; build.SetRenderAttachment(shafts,0,AccessFlags.WriteAll); build.UseTexture(resources.cameraDepthTexture);
                    if (resources.mainShadowsTexture.IsValid()) build.UseTexture(resources.mainShadowsTexture);
                    build.SetRenderFunc(static (Data d, RasterGraphContext c) => c.cmd.DrawProcedural(Matrix4x4.identity,d.Material,0,MeshTopology.Triangles,3,1));
                }
                using (var build = graph.AddRasterRenderPass<Data>("Forest haze",out var data))
                {
                    data.Material = material; data.Shafts = shafts; data.Size = new Vector4(w,h,1f/w,1f/h);
                    build.SetRenderAttachment(resources.activeColorTexture,0); build.UseTexture(shafts); build.UseTexture(resources.cameraDepthTexture); build.AllowGlobalStateModification(true);
                    build.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                    {
                        c.cmd.SetGlobalTexture(Map,d.Shafts); c.cmd.SetGlobalVector(Size,d.Size); c.cmd.DrawProcedural(Matrix4x4.identity,d.Material,1,MeshTopology.Triangles,3,1);
                    });
                }
            }
        }
    }
}
