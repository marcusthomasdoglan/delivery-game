// Things people made: the boat, houses, bridges, packages and the couriers' clothes. Photo wood or woven cloth over their
// own colors, in the same light as the forest. The shadow and depth passes are those of URP Lit (17.7).
Shader "Delivery Game/Forest Thing"
{
    Properties
    {
        _Skin("0 plain, 1 painted wood, 2 cloth and skin, 3 house, 4 a model painted in full detail", Float) = 0
        _Grain("Size of the pattern", Float) = 1
        [MainTexture] _BaseMap("Color", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0,1)) = .3
        [NoScaleOffset] _MetallicGlossMap("Smoothness in alpha", 2D) = "white" {}
        [Normal][NoScaleOffset] _BumpMap("Normals", 2D) = "bump" {}
        [HDR] _EmissionColor("Glow", Color) = (0,0,0)
        [NoScaleOffset] _EmissionMap("Glow", 2D) = "white" {}
        [HideInInspector] _Cutoff("", Float) = .5
        [HideInInspector] _Cull("", Float) = 2
        [HideInInspector] _BumpScale("", Float) = 1
        [HideInInspector] _Surface("", Float) = 0
        [HideInInspector] _DetailAlbedoMapScale("", Float) = 1
        [HideInInspector] _DetailNormalMapScale("", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ThingVertex
            #pragma fragment ThingFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "ForestLook.hlsl"
            float _Skin, _Grain;
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 own : TEXCOORD1; float3 normal : TEXCOORD2; float4 tangent : TEXCOORD3; float3 side : TEXCOORD4; float2 uv : TEXCOORD5; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float3 Size() { float4x4 m = GetObjectToWorldMatrix(); return float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22)); }
            Varyings ThingVertex(Attributes i)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); float3 size = Size();
                o.world = TransformObjectToWorld(i.position.xyz); o.position = TransformWorldToHClip(o.world); o.own = i.position.xyz * size; o.side = i.normal / max(size, 1e-4);
                o.normal = TransformObjectToWorldNormal(i.normal); o.tangent = float4(TransformObjectToWorldDir(i.tangent.xyz), i.tangent.w * GetOddNegativeScale()); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); return o;
            }
            half4 ThingFragment(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb, n = normalize(i.normal);
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv)); float3 t = i.tangent.xyz;
                if (dot(t, t) > .01) n = normalize(b.x * t + b.y * (cross(n, t) * i.tangent.w) + b.z * n);
                if (!front) n = -n;
                half smooth = _Smoothness * SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_BaseMap, i.uv).a;
                ForestSurface s; s.glow = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb; s.thin = 0; s.shade = 1; s.wet = 1; s.rough = 1 - smooth; int skin = (int)(_Skin + .5);
                [branch] if (skin == 1)
                {
                    half3 side = normalize(i.side), was = side, wood; ForestWrap(TEXTURE2D_ARGS(_ForestPlank, sampler_LinearRepeat_Aniso4), _ForestPlankN, i.own, .9 * _Grain, .6, side, wood);
                    n = normalize(n + mul((float3x3)GetObjectToWorldMatrix(), (side - was) / Size()));
                    half grey = dot(wood, half3(.2126, .7152, .0722)); a *= lerp(.55, 1.5, saturate(grey * 3.2)) * half3(.75, .72, .68);
                    s.rough = min(s.rough, .55);
                    // Wet and dark where it touches the river.
                    half wet = smoothstep(.16, .02, i.world.y - _ForestWater); a *= 1 - .45 * wet; s.rough = lerp(s.rough, .22, wet);
                }
                else if (skin == 3)
                {
                    // Weathered walls, and moss with real tufts wherever the model is green.
                    half3 side = normalize(i.side), was = side, stone; ForestWrap(TEXTURE2D_ARGS(_ForestStone, sampler_LinearRepeat_Aniso4), _ForestStoneN, i.own, .8 * _Grain, .8, side, stone);
                    half green = smoothstep(.0, .05, a.g - max(a.r, a.b) * 1.05); float4 tuft = Grain(i.world * 34), broad = Grain(i.world * .9);
                    a = lerp(ForestMute(a, .72) * lerp(.55, 1.4, saturate(dot(stone, half3(.2126, .7152, .0722)) * 3.2)) * (.7 + .5 * broad.x), half3(.058, .082, .014) * (.35 + 1.3 * tuft.x) * (.6 + .8 * broad.y), green);
                    n = normalize(n + mul((float3x3)GetObjectToWorldMatrix(), (side - was) / Size()) * (1 - green * .6) + (tuft.yzw - .5) * (green * .8)); s.rough = .8;
                }
                else if (skin == 4)
                {
                    // Houses and posts that bring their own wood, stone and rust: only as muted as the forest, blotched by the weather and damp near the ground.
                    float4 broad = Grain(i.world * .55), fine = Grain(i.world * 7); half damp = smoothstep(1.4, .1, i.own.y + broad.y * .9) * .4;
                    a = ForestMute(a, .8) * (.62 + .55 * broad.x) * (.86 + .28 * fine.x) * (1 - damp); s.rough = lerp(.78, .55, damp);
                    // Lamp light behind the windows hardly shows by day.
                    s.glow *= lerp(1, .22, smoothstep(.004, .12, dot(_ForestTop.rgb, half3(.33, .34, .33))));
                }
                else if (skin == 2)
                {
                    // Woven cloth on what is white or grey. Faces, hair and straps stay smooth.
                    half most = max(a.r, max(a.g, a.b)), cloth = 1 - smoothstep(.22, .42, (most - min(a.r, min(a.g, a.b))) / max(most, .01)); float3 q = float3(i.uv * (420 * _Grain), .5);
                    a = ForestMute(a, .75) * lerp(.95, (.72 + .4 * Grain(q * .8).x) * (.86 + .28 * Grain(q * .07).y), cloth); n = normalize(n + (Grain(q).yzw - .5) * (.35 * cloth)); s.rough = lerp(.6, .85, cloth);
                }
                s.color = a; s.normal = n; return half4(ForestLight(s, i.world, i.position), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
