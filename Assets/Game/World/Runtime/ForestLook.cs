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
        private VeilPass veil;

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
            haze = new Material(shader) { hideFlags = HideFlags.DontSave }; pass = new HazePass(haze); veil = new VeilPass(haze);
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
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(veil);
        }
        internal void Close()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            foreach (Object o in new Object[] { grain, haze }) if (o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
        }

        // Mixes the fading leaves around the eye in a picture of their own and lays it over the rest. After the haze, which would take them for what stands behind them.
        private sealed class VeilPass : ScriptableRenderPass
        {
            private static readonly int Turn = Shader.PropertyToID("_VeilTurn"), Mix = Shader.PropertyToID("_VeilMix"), Near = Shader.PropertyToID("_VeilNear"), Cover = Shader.PropertyToID("_VeilCover");
            private static readonly ShaderTagId Lit = new ShaderTagId("UniversalForward");
            private readonly Material material;
            private sealed class Data { internal Material Material; internal RendererListHandle Leaves; internal float Turn; internal TextureHandle Mix, Near, Cover; }
            internal VeilPass(Material m) { material = m; renderPassEvent = RenderPassEvent.AfterRenderingTransparents; }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>(); var camera = frame.Get<UniversalCameraData>(); var drawn = frame.Get<UniversalRenderingData>();
                var size = camera.cameraTargetDescriptor;
                TextureHandle Picture(string name, UnityEngine.Experimental.Rendering.GraphicsFormat format) => graph.CreateTexture(new TextureDesc(size.width,size.height)
                    { name = name, colorFormat = format, clearBuffer = true, clearColor = UnityEngine.Color.clear, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp });
                const UnityEngine.Experimental.Rendering.GraphicsFormat Light = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
                var mix = Picture("Veil mix",Light); var near = Picture("Veil nearest",Light); var cover = Picture("Veil cover",UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm);
                var settings = RenderingUtils.CreateDrawingSettings(Lit,drawn,camera,frame.Get<UniversalLightData>(),SortingCriteria.CommonOpaque);
                for (int turn = 0; turn < 2; turn++)
                    using (var build = graph.AddRasterRenderPass<Data>(turn == 0 ? "Veil leaves" : "Veil nearest leaves",out var data))
                    {
                        var filter = new FilteringSettings(new RenderQueueRange(ForestWind.VeilQueue+turn,ForestWind.VeilQueue+turn));
                        data.Leaves = graph.CreateRendererList(new RendererListParams(drawn.cullResults,settings,filter)); data.Turn = turn+1; build.UseRendererList(data.Leaves);
                        build.SetRenderAttachment(turn == 0 ? mix : near,0); if (turn == 0) build.SetRenderAttachment(cover,1);
                        build.SetRenderAttachmentDepth(resources.activeDepthTexture,turn == 0 ? AccessFlags.Read : AccessFlags.ReadWrite);
                        if (resources.mainShadowsTexture.IsValid()) build.UseTexture(resources.mainShadowsTexture);
                        if (resources.additionalShadowsTexture.IsValid()) build.UseTexture(resources.additionalShadowsTexture);
                        if (resources.ssaoTexture.IsValid()) build.UseTexture(resources.ssaoTexture);
                        build.AllowGlobalStateModification(true);
                        build.SetRenderFunc(static (Data d, RasterGraphContext c) => { c.cmd.SetGlobalFloat(Turn,d.Turn); c.cmd.DrawRendererList(d.Leaves); c.cmd.SetGlobalFloat(Turn,0); });
                    }
                using (var build = graph.AddRasterRenderPass<Data>("Veil",out var data))
                {
                    data.Material = material; data.Mix = mix; data.Near = near; data.Cover = cover; build.UseTexture(mix); build.UseTexture(near); build.UseTexture(cover);
                    build.SetRenderAttachment(resources.activeColorTexture,0); build.AllowGlobalStateModification(true);
                    build.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                    {
                        c.cmd.SetGlobalTexture(Mix,d.Mix); c.cmd.SetGlobalTexture(Near,d.Near); c.cmd.SetGlobalTexture(Cover,d.Cover); c.cmd.DrawProcedural(Matrix4x4.identity,d.Material,2,MeshTopology.Triangles,3,1);
                    });
                }
            }
        }

        private sealed class HazePass : ScriptableRenderPass
        {
            private static readonly int Depth = Shader.PropertyToID("_ForestDepth"), Map = Shader.PropertyToID("_ForestShaftMap"), Size = Shader.PropertyToID("_ShaftSize");
            private readonly Material material;
            private sealed class Data { internal Material Material; internal TextureHandle Shafts, Depth; internal Vector4 Size; }
            internal HazePass(Material m) { material = m; renderPassEvent = RenderPassEvent.AfterRenderingTransparents; ConfigureInput(ScriptableRenderPassInput.Depth); }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>(); var camera = frame.Get<UniversalCameraData>();
                var picture = camera.cameraTargetDescriptor; int w = Mathf.Max(1,picture.width/2), h = Mathf.Max(1,picture.height/2);
                var half = new TextureDesc(w,h) { name = "Forest shafts", colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_SFloat, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var shafts = graph.CreateTexture(half);
                // The river writes depth after the opaque depth copy. Use the actual visible surface, including dry pits.
                var depth = picture.msaaSamples == 1 ? resources.activeDepthTexture : resources.cameraDepthTexture;
                using (var build = graph.AddRasterRenderPass<Data>("Forest shafts",out var data))
                {
                    data.Material = material; build.SetRenderAttachment(shafts,0,AccessFlags.WriteAll); data.Depth = depth; build.UseTexture(depth);
                    if (resources.mainShadowsTexture.IsValid()) build.UseTexture(resources.mainShadowsTexture);
                    build.AllowGlobalStateModification(true);
                    build.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                    {
                        c.cmd.SetGlobalTexture(Depth,d.Depth);
                        c.cmd.DrawProcedural(Matrix4x4.identity,d.Material,0,MeshTopology.Triangles,3,1);
                    });
                }
                using (var build = graph.AddRasterRenderPass<Data>("Forest haze",out var data))
                {
                    data.Material = material; data.Shafts = shafts; data.Size = new Vector4(w,h,1f/w,1f/h);
                    build.SetRenderAttachment(resources.activeColorTexture,0); build.UseTexture(shafts); data.Depth = depth; build.UseTexture(depth); build.AllowGlobalStateModification(true);
                    build.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                    {
                        c.cmd.SetGlobalTexture(Depth,d.Depth); c.cmd.SetGlobalTexture(Map,d.Shafts); c.cmd.SetGlobalVector(Size,d.Size); c.cmd.DrawProcedural(Matrix4x4.identity,d.Material,1,MeshTopology.Triangles,3,1);
                    });
                }
            }
        }
    }
}
