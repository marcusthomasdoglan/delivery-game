// Rain around the eye: falling streaks, and small splashes where drops hit the ground. The mesh holds one random number
// triple per drop. Drops belong to places in the world, so they stay where they are when the eye moves through them.
Shader "Delivery Game/Forest Rain"
{
    Properties
    {
        _Color ("Color", Color) = (.7,.76,.78,1)
        _Strength ("Strength", Float) = 0
        [NoScaleOffset] _Ground ("Height of the ground", 2D) = "black" {}
        _MapSize ("Size of the map in metres", Float) = 800
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+60" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Strength, _MapSize;
            CBUFFER_END
            TEXTURE2D(_Ground); // Core.hlsl brings sampler_LinearClamp.
            struct Attributes { float4 own : POSITION; float4 corner : TEXCOORD0; }; // Corner from -1 to 1, 1 for a splash, a random number.
            struct Varyings { float4 position : SV_POSITION; float4 at : TEXCOORD0; float light : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o; float3 eye = GetCameraPositionWS(); float2 c = v.corner.xy; float r = v.corner.w, t = _Time.y; o.at = float4(c, v.corner.z, 0);
                if (v.corner.z < .5)
                {
                    float3 box = float3(24, 15, 24), wind = float3(.9, -13 - 4 * r, .4);
                    float3 p = eye + (frac(v.own.xyz + (wind * t - eye) / box) - .5) * box;
                    float far = distance(p, eye); float3 fall = normalize(wind), side = normalize(cross(fall, eye - p) + float3(.0001, 0, 0));
                    p += fall * (c.y * (.22 + .2 * r)) + side * (c.x * max(.0035, far * .0009));
                    o.light = saturate((far - .7) / 1.2) * smoothstep(12, 7, far) * (.45 + .55 * r);
                    o.position = TransformWorldToHClip(p);
                }
                else
                {
                    float beat = t * (1.7 + r) + r * 31, life = frac(beat); float2 box = float2(18, 18);
                    // Every drop lands somewhere else.
                    float2 own = frac(v.own.xz + frac(sin(floor(beat) * float2(12.9898, 78.233)) * 43758.5453));
                    float2 q = eye.xz + (frac(own - eye.xz / box) - .5) * box;
                    float3 p = float3(q.x, SAMPLE_TEXTURE2D_LOD(_Ground, sampler_LinearClamp, (q + .39) / _MapSize, 0).r, q.y);
                    float size = .02 + .07 * life, far = distance(p, eye);
                    p += UNITY_MATRIX_V[0].xyz * (c.x * size) + float3(0, (c.y * .5 + .5) * size * 1.5 + .02, 0);
                    o.light = (1 - life) * smoothstep(9, 5, far) * saturate(far - .6);
                    o.at.w = life; o.position = TransformWorldToHClip(p);
                }
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float a;
                if (i.at.z < .5) a = (1 - i.at.x * i.at.x) * (1 - i.at.y * i.at.y) * .3;
                else { float2 c = float2(i.at.x, i.at.y * .5 + .5); float d = length(c); a = smoothstep(.35, .7, d) * smoothstep(1, .8, d) * .5; }
                a *= i.light * _Strength;
                return half4(_Color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
