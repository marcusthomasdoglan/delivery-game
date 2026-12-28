// World text that is hidden by objects in front of it, fades into fog, and never shows backwards.
Shader "DeliveryGame/Label"
{
    Properties { _MainTex ("Font", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Back
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Input { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float fog : TEXCOORD1; };
            Varyings Vert(Input v)
            {
                Varyings o;
                o.position = TransformObjectToHClip(v.position.xyz);
                o.uv = v.uv; o.color = v.color; o.fog = ComputeFogFactor(o.position.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half alpha = i.color.a * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                return half4(MixFog(i.color.rgb, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
