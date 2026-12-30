// The river: it mirrors the trees, the boat and the sky, drifts along its course, foams along the banks and lets the
// riverbed show where it is shallow. Mirroring looks the reflected ray up in the picture that was drawn so far;
// where that has nothing to offer it falls back on the colors of the sky and the trees.
Shader "Delivery Game/Forest River"
{
    Properties
    {
        _Deep ("Deep water", Color) = (.05,.12,.10,1)
        _Shallow ("Shallow water", Color) = (.23,.33,.20,1)
        _Foam ("Foam", Color) = (.78,.84,.76,1)
        _SkyTop ("Sky", Color) = (.4,.6,.8,1)
        _SkyLow ("Horizon", Color) = (.6,.7,.7,1)
        _Trees ("Trees that are not in the picture", Color) = (.1,.16,.12,1)
        _Clear ("Depth in metres at which the bed disappears", Float) = 1.1
        _Flow ("Metres per second", Float) = .55
        _Ripple ("Height of the ripples", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-50" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One Zero
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Deep, _Shallow, _Foam, _SkyTop, _SkyLow, _Trees;
            float _Clear, _Flow, _Ripple;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; float2 along : TEXCOORD1; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 course : TEXCOORD1; // Metres from the middle, metres along the river, and the way it flows.
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.course = float4(v.uv, v.along);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * f * (f * (f * 6 - 15) + 10);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            // Two layers that slide over each other, so the pattern never repeats or just scrolls past.
            float Height(float2 q, float t)
            {
                return Noise(q * float2(1.1, .55) - float2(0, t * .55)) * .55 + Noise(q * float2(2.3, 1.5) + float2(t * .23, -t * .8)) * .3 + Noise(q * 5.1 - float2(t * .3, t * 1.1)) * .15;
            }
            float SceneDepth(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }

            half4 Mirror(float3 from, float3 way, float jitter)
            {
                float far = .25 + jitter * .2, step = .45; float2 uv = 0; float before = 0;
                [loop] for (int i = 0; i < 26; i++)
                {
                    float3 p = from + way * far; float4 clip = TransformWorldToHClip(p);
                    if (clip.w <= .05) break;
                    uv = clip.xy / clip.w * .5 + .5;
                    #if UNITY_UV_STARTS_AT_TOP
                    uv.y = 1 - uv.y;
                    #endif
                    if (any(uv < 0) || any(uv > 1)) break;
                    float gap = clip.w - SceneDepth(uv);
                    if (gap > 0)
                    {
                        // Things far in front of the ray only hide it.
                        if (gap > step * 1.6 + .6) { before = far; far += step; step *= 1.17; continue; }
                        float low = before, high = far;
                        for (int k = 0; k < 4; k++)
                        {
                            float mid = (low + high) * .5; float4 c = TransformWorldToHClip(from + way * mid); float2 at = c.xy / c.w * .5 + .5;
                            #if UNITY_UV_STARTS_AT_TOP
                            at.y = 1 - at.y;
                            #endif
                            if (c.w > SceneDepth(at)) { high = mid; uv = at; } else low = mid;
                        }
                        float2 edge = smoothstep(0, .12, uv) * smoothstep(1, .88, uv);
                        return half4(SampleSceneColor(uv), edge.x * edge.y);
                    }
                    before = far; far += step; step *= 1.17;
                }
                return 0;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y; float3 eye = GetCameraPositionWS(); float3 view = i.world - eye; float far = length(view); view /= far;
                float2 uv = GetNormalizedScreenSpaceUV(i.position);
                float2 course = i.course.xy; float2 flow = normalize(i.course.zw + float2(1e-4, 0)), across = float2(flow.y, -flow.x);
                float2 q = float2(course.x, course.y - t * _Flow);

                // Ripples; calmer far away, where they would only shimmer.
                float e = .06 + far * .004, h = Height(q, t);
                float2 slope = float2(Height(q + float2(e, 0), t) - h, Height(q + float2(0, e), t) - h) / e * _Ripple;
                float calm = 1 / (1 + far * .045);
                slope *= .16 * calm;
                float3 normal = normalize(float3(-(across * slope.x + flow * slope.y), 1).xzy);

                // How much water is below, straight down.
                float bed = SceneDepth(uv), here = i.position.w; float depth = max(0, bed - here) * saturate(-view.y + .05);
                float2 bent = uv + normal.xz * .045 * saturate(depth * 1.5) / (1 + far * .08);
                float bedBent = SceneDepth(bent); if (bedBent > here) { depth = (bedBent - here) * saturate(-view.y + .05); } else bent = uv;

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                float lit = sun.shadowAttenuation;
                half3 ambient = SampleSH(float3(0, 1, 0)), light = ambient + sun.color * lit * saturate(sun.direction.y) * .55;

                float hide = 1 - exp(-depth * 2.6 / _Clear);
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(.1, 1.6, depth / _Clear)) * light;
                half3 color = lerp(SampleSceneColor(bent) * lerp(half3(1, 1, 1), half3(.72, .86, .66), saturate(depth * 2)), body, hide);

                // The mirror.
                float3 bounce = reflect(view, normal); bounce.y = max(bounce.y, .03); bounce = normalize(bounce);
                half3 sky = lerp(_SkyLow.rgb, _SkyTop.rgb, smoothstep(0, .55, bounce.y));
                half3 back = lerp(_Trees.rgb, sky, smoothstep(.12, .5, bounce.y + (Noise(i.world.xz * .13) - .5) * .16));
                half4 seen = Mirror(i.world + float3(0, .02, 0), bounce, Hash(i.position.xy));
                half3 mirror = lerp(back, seen.rgb, seen.a);
                float facing = saturate(dot(-view, normal)), fresnel = .03 + .97 * pow(1 - facing, 4.2);
                color = lerp(color, mirror, saturate(fresnel * 1.05) * .92);

                // Glints of the sun, or of the moon.
                float3 half_ = normalize(sun.direction - view); // Moonlight only just shows on the water.
                float glint = pow(saturate(dot(normal, half_)), 420) * 7 + pow(saturate(dot(normal, half_)), 60) * .16;
                color += sun.color * glint * lit * min(1, max(sun.color.r, sun.color.g) * 1.6 + .06);

                // Foam where the water meets something, and a few lazy streaks that follow the current.
                float lace = Noise(q * 3.1 + float2(t * .1, 0)) * .6 + Noise(q * 7.3 - float2(0, t * .25)) * .4;
                float shore = smoothstep(.2, .01, depth) * smoothstep(.5, .74, lace + smoothstep(.09, 0, depth) * .34);
                float streak = smoothstep(.6, .72, Noise(float2(q.x * .7, q.y * .11))) * smoothstep(.6, .72, Noise(float2(q.x * 5.2, q.y * .9)) * .6 + lace * .4) * .16;
                float foam = saturate(shore * .6 + streak) * smoothstep(70, 25, far);
                color = lerp(color, _Foam.rgb * (light * .62), foam);

                #if defined(_CLUSTER_LIGHT_LOOP)
                // Lanterns and flashlights light the water too.
                InputData inputData = (InputData)0; inputData.normalizedScreenSpaceUV = uv; inputData.positionWS = i.world;
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light lamp = GetAdditionalLight(lightIndex, i.world, half4(1,1,1,1));
                    half3 power = lamp.color * lamp.distanceAttenuation * lamp.shadowAttenuation;
                    float3 mid = normalize(lamp.direction - view);
                    color += power * (body * saturate(lamp.direction.y) * .8 / max(light, .05) * .35 + pow(saturate(dot(normal, mid)), 90) * .5 + _Foam.rgb * foam * .3);
                LIGHT_LOOP_END
                #endif

                float fog = far * unity_FogParams.x;
                color = lerp(unity_FogColor.rgb, color, saturate(exp2(-fog * fog)));
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
