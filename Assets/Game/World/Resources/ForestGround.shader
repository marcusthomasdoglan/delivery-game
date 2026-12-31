// The forest floor: photo mud with moss, darker and wetter toward the river. The painted layers decide where trails,
// moss and bare mud are. The shadow and depth passes are those of URP's terrain (17.7).
Shader "Delivery Game/Forest Ground"
{
    Properties
    {
        [HideInInspector] _Control("Control", 2D) = "red" {}
        [HideInInspector] _MainTex("Base", 2D) = "grey" {}
        [HideInInspector] _BaseColor("Color", Color) = (1,1,1,1)
        [HideInInspector] _TerrainHolesTexture("Holes", 2D) = "white" {}
        [ToggleUI] _EnableInstancedPerPixelNormal("Normals per pixel", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "False" "TerrainCompatible" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVertex
            #pragma fragment GroundFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #define _TERRAIN_INSTANCED_PERPIXEL_NORMAL
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "ForestLook.hlsl"
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; };
            Varyings GroundVertex(Attributes i)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(i); TerrainInstancing(i.position, i.normal, i.uv);
                o.world = TransformObjectToWorld(i.position.xyz); o.position = TransformWorldToHClip(o.world); o.normal = TransformObjectToWorldNormal(i.normal); o.uv = i.uv; return o;
            }
            half4 GroundFragment(Varyings i) : SV_Target
            {
                half3 n = i.normal; float3 p = i.world;
                #ifdef ENABLE_TERRAIN_PERPIXEL_NORMAL
                n = SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, (i.uv / _TerrainHeightmapRecipSize.zw + .5) * _TerrainHeightmapRecipSize.xy).rgb * 2 - 1;
                #endif
                n = normalize(n); half3 round = n, a;
                // Fallen leaves, trail, mud, river bank; whatever is missing is the river bed.
                half4 paint = SAMPLE_TEXTURE2D(_Control, sampler_Control, (i.uv * (_Control_TexelSize.zw - 1) + .5) * _Control_TexelSize.xy);
                ForestWrap(TEXTURE2D_ARGS(_ForestMud, sampler_LinearRepeat_Aniso4), _ForestMudN, p, .45, .9, n, a);
                float above = p.y - _ForestWater; float4 broad = Grain(p * .7), fine = Grain(p * 14);
                half moss = smoothstep(.5, .7, broad.x + (paint.r - .5) * .16 - paint.g * .3) * smoothstep(.35, .75, round.y) * smoothstep(.05, .5, above) * .7;
                a = lerp(a, a * half3(1.28, 1.16, 1.0), paint.g); // Trodden trails are paler and stay clear of moss.
                a *= lerp(1.15, .6, smoothstep(.5, 0, above));
                a = lerp(a, half3(.05, .075, .015) * (.5 + fine.x), moss); n = normalize(n + (fine.yzw - .5) * (moss * .6));
                ForestSurface s; s.color = a; s.normal = n; s.glow = 0; s.thin = 0; s.shade = 1; s.wet = 1; s.rough = above < -.03 ? .9 : lerp(.85, .3, smoothstep(.45, .05, above));
                return half4(ForestLight(s, p, i.position), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Terrain/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Terrain/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Terrain/Lit/DEPTHNORMALS"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
