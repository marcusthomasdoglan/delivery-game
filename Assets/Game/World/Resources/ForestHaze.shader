// Laid over the finished picture before the color grading: haze that turns golden toward the sun, mist that lies on the
// river, and shafts of sunlight. The first pass measures the shafts in a half size picture, the second adds everything.
Shader "Delivery Game/Forest Haze"
{
    HLSLINCLUDE
    #pragma target 3.5
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "ForestLook.hlsl"
    float4 _ShaftSize; // Size of the half size picture and of one of its dots.
    float4 _ForestShafts; // Strength, how far they reach, mist on the water, how light far trees are against the sky.
    struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float3 way : TEXCOORD1; };
    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o; o.position = GetFullScreenTriangleVertexPosition(id); o.uv = GetFullScreenTriangleTexCoord(id);
        float4 far = mul(UNITY_MATRIX_I_VP, float4(o.position.xy, .5, 1)); o.way = far.xyz / far.w - GetCameraPositionWS(); return o;
    }
    // Way to what is seen, and its distance. The river does not show in the depth picture, but it is flat.
    float3 See(Varyings i, out float far, out bool sky)
    {
        float raw = SampleSceneDepth(i.uv); float3 way = normalize(i.way);
        sky = raw == UNITY_RAW_FAR_CLIP_VALUE; far = LinearEyeDepth(raw, _ZBufferParams) / max(.05, dot(way, -UNITY_MATRIX_V[2].xyz));
        float river = way.y < -1e-4 ? (_ForestWater - GetCameraPositionWS().y) / way.y : 1e5; if (river > 0 && river < far) { far = river; sky = false; }
        return way;
    }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            Name "Shafts"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            float2 Frag(Varyings i) : SV_Target
            {
                float far; bool sky; float3 way = See(i, far, sky), eye = GetCameraPositionWS();
                float end = min(far, _ForestShafts.y), light = 0;
                static const float order[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                uint2 dot4 = (uint2)i.position.xy & 3; float start = (order[dot4.y * 4 + dot4.x] + .5) / 16;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                [loop] for (int k = 0; k < 20; k++)
                {
                    float t = (k + start) / 20 * end; float4 c = TransformWorldToShadowCoord(eye + way * t);
                    light += (BEYOND_SHADOW_FAR(c) ? 1 : SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, c.xyz)) * exp(-t * .012);
                }
                #endif
                return float2(light / 20 * end / _ForestShafts.y, min(far, 500));
            }
            ENDHLSL
        }
        Pass
        {
            Name "Haze"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_ForestShaftMap);
            half4 Frag(Varyings i) : SV_Target
            {
                float far; bool sky; float3 way = See(i, far, sky);
                float under = _ForestWater - GetCameraPositionWS().y;
                [branch] if (under > 0)
                {
                    // Below the surface: murky water with a little light from above. After a few metres there is nothing left to see.
                    float top = way.y > 1e-3 ? under / way.y : 1e5; bool out_ = sky || top < far; float through = out_ ? min(top, 60) : far;
                    half hide = 1 - exp(-through * .5); if (out_) hide = lerp(1, hide, smoothstep(.52, .78, way.y)); // Seen at a flat angle the surface is a mirror.
                    half3 light = (_ForestLow.rgb + _ForestTop.rgb) * half3(.13, .2, .125);
                    half3 murk = light * (lerp(.16, 1.25, smoothstep(-.45, 1, way.y)) * exp(-under * .3));
                    float2 p = GetCameraPositionWS().xz + way.xz * min(top, 40); float t = _Time.y;
                    float wave = sin(p.x * 2.3 + sin(p.y * 1.7 + t) * 1.4 + t * .8) * sin(p.y * 2.9 - t * 1.1 + sin(p.x * 2.1 - t * .6));
                    murk += light * (wave * wave * .9 * exp(-top * .35));
                    return half4(murk * hide, hide);
                }
                // Sixteen neighbours together hold every start of the march, so the pattern cancels out. Others count less.
                float2 total = 1e-4; int2 at = (int2)(i.uv * _ShaftSize.xy - 1.5);
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
                {
                    float2 q = LOAD_TEXTURE2D(_ForestShaftMap, clamp(at + int2(x, y), 0, (int2)_ShaftSize.xy - 1)).xy;
                    float w = 1 / (.02 + abs(min(q.y, _ForestShafts.y) - min(far, _ForestShafts.y)) / far); total += float2(q.x, 1) * w;
                }
                half s = saturate(dot(way, _ForestSun.xyz)); s *= s;
                float f = far * unity_FogParams.x; half haze = sky ? 0 : 1 - saturate(exp2(-f * f));
                // The fog in the shaders has one color. This turns it into that of the sky behind, a little darker for whatever stands up against it.
                half3 c = (ForestAir(way) * lerp(1, _ForestShafts.w, smoothstep(-.02, .12, way.y)) - unity_FogColor.rgb) * haze;
                float up = GetCameraPositionWS().y + way.y * far - _ForestWater, g = far * .02; half low = sky ? 0 : exp(-max(0, up) * .55) * (1 - exp(-g * g)) * .75 * _ForestShafts.z;
                c = c * (1 - low) + ForestHaze(way) * low;
                half3 beam = max(0, _ForestGlow.rgb - _ForestLow.rgb * .25); // The color of sunlit dust.
                c += beam * (total.x / total.y * _ForestShafts.x * (.25 + 1.6 * s));
                return half4(c, low);
            }
            ENDHLSL
        }
        Pass
        {
            // The leaves right around the eye, mixed by ForestWind.shader.
            Name "Veil"
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_VeilMix); TEXTURE2D(_VeilCover); TEXTURE2D(_VeilNear);
            half4 Frag(Varyings i) : SV_Target
            {
                // A leaf hides as much of what is behind it as it is solid. What it lets through of the others shows their mix.
                int2 at = (int2)i.position.xy; float4 near = LOAD_TEXTURE2D(_VeilNear, at), mix = LOAD_TEXTURE2D(_VeilMix, at);
                float cover = max(near.a, LOAD_TEXTURE2D(_VeilCover, at).r); if (cover <= .002) discard;
                return half4(lerp(mix.rgb / max(mix.a, 1e-6), near.rgb, near.a / cover), saturate(cover));
            }
            ENDHLSL
        }
    }
}
