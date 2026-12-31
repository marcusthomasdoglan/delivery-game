// The brown pools of the swamp. Flat water that mirrors dark trees low down and the sky above them, with rings where raindrops hit it.
Shader "Delivery Game/Forest Pool"
{
    Properties
    {
        _Mud ("Water", Color) = (.052,.05,.032,1)
        _SkyTop ("Sky", Color) = (.3,.35,.35,1)
        _SkyLow ("Horizon", Color) = (.35,.4,.4,1)
        _Rain ("Rings", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-40" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Mud, _SkyTop, _SkyLow;
            float _Rain;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; };
            Varyings Vert(float4 v : POSITION) { Varyings o; o.world = TransformObjectToWorld(v.xyz); o.position = TransformWorldToHClip(o.world); return o; }
            float2 Hash(float2 p) { float3 q = frac(p.xyx * float3(.1031, .1030, .0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
            // One drop at a time in each square, each time somewhere else.
            float2 Rings(float2 p, float t)
            {
                float2 cell = floor(p), slope = 0;
                for (int k = 0; k < 9; k++)
                {
                    float2 at = cell + float2(k % 3 - 1, k / 3 - 1), own = Hash(at); float beat = t * (.8 + .5 * own.x) + own.y * 9;
                    float life = frac(beat); float2 d = p - at - Hash(at + floor(beat) * 7.1); float r = length(d) + 1e-4, w = (r - life * .85) * 24;
                    slope += d / r * (sin(w) * exp(-w * w * .12) * (1 - life) * (1 - life));
                }
                return slope;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 view = i.world - GetCameraPositionWS(); float far = length(view); view /= far; float t = _Time.y, calm = 1 / (1 + far * .12);
                float2 slope = (Rings(i.world.xz * 2.1, t) + .6 * Rings(i.world.xz * 3.7 + 11, t * 1.2)) * (.3 * _Rain * calm);
                slope += float2(sin(i.world.x * 3.1 + t * .9 + i.world.z), cos(i.world.z * 2.7 - t * .7 + i.world.x)) * .012 * calm;
                float3 normal = normalize(float3(-slope.x, 1, -slope.y));
                float depth = max(0, LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.position)), _ZBufferParams) - i.position.w) * saturate(-view.y + .06);
                float3 bounce = reflect(view, normal); float fresnel = .03 + .97 * pow(1 - saturate(dot(-view, normal)), 4);
                half3 light = SampleSH(float3(0, 1, 0)) + _MainLightColor.rgb * saturate(_MainLightPosition.y) * .08;
                half3 color = lerp(_Mud.rgb * light * 2, lerp(_SkyLow.rgb * lerp(.12, .5, smoothstep(.06, .34, bounce.y + slope.x * .4 + .05 * sin(i.world.x * .9 + i.world.z * 1.7))), _SkyTop.rgb * .6, smoothstep(.3, .8, bounce.y)), saturate(fresnel + length(slope) * .25));
                float alpha = smoothstep(.003, .05, depth) * saturate(.62 + depth * 2 + fresnel);
                float fog = far * unity_FogParams.x; color = lerp(unity_FogColor.rgb, color, saturate(exp2(-fog * fog)));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
