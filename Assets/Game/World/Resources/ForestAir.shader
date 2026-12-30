// Low mist, fireflies and sun rays. All three are flat sheets that turn toward the camera and only add to the picture
// behind them. The meshes stay still; everything that moves is worked out here.
Shader "Delivery Game/Forest Air"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Strength ("Strength", Float) = 0
        _Kind ("0 mist, 1 fireflies, 2 rays", Float) = 0
        _SunWay ("Toward the sun", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+50" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _SunWay;
            float _Strength, _Kind;
            CBUFFER_END
            float _ForestWater; // Height of the river, which does not show in the depth texture.

            struct Attributes
            {
                float4 middle : POSITION;
                float4 corner : TEXCOORD0; // Corner from -1 to 1, then a random number and a brightness.
                float2 size : TEXCOORD1;   // Half the width and height in metres.
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 at : TEXCOORD0; // Corner, distance to the eye, random number.
                float3 world : TEXCOORD1;
                float light : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = v.middle.xyz, eye = GetCameraPositionWS();
                float2 corner = v.corner.xy; float own = v.corner.z, t = _Time.y; o.light = v.corner.w;
                if (_Kind < .5)
                {
                    p.xz += float2(.83, .56) * (sin(t * .11 + own * 40) * 1.6) + float2(-.56, .83) * (sin(t * .07 + own * 71) * 1.1);
                    float3 side = normalize(cross(float3(0, 1, 0), float3(eye.x - p.x, 0, eye.z - p.z) + float3(.0001, 0, 0)));
                    p += side * (corner.x * v.size.x) + float3(0, corner.y * v.size.y, 0);
                }
                else if (_Kind < 1.5)
                {
                    float a = own * 90;
                    p += float3(sin(t * .37 + a) + .4 * sin(t * 1.3 + a * 2.1), .45 * sin(t * .51 + a * 1.7), cos(t * .33 + a * 1.3) + .4 * sin(t * 1.1 + a)) * .8;
                    // A slow rise and a long pause, each at its own time.
                    float beat = frac(t * (.16 + .1 * own) + own * 17);
                    o.light *= smoothstep(0, .12, beat) * smoothstep(.5, .2, beat);
                    // Far ones stay at least about a pixel wide.
                    float size = v.size.x * max(1, distance(p, eye) / 14);
                    p += (UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y) * size;
                }
                else
                {
                    float3 up = _SunWay.xyz, side = normalize(cross(up, eye - p) + float3(.0001, 0, 0));
                    p += up * ((corner.y * .5 + .5) * v.size.y) + side * (corner.x * v.size.x);
                }
                o.world = p;
                o.position = TransformWorldToHClip(p);
                o.at = float4(corner, distance(p, eye), own);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 c = i.at.xy; float far = i.at.z, own = i.at.w, t = _Time.y;
                float fog = far * unity_FogParams.x, clear = saturate(exp2(-fog * fog));
                float behind = LinearEyeDepth(SampleSceneDepth(i.position.xy / _ScaledScreenParams.xy), _ZBufferParams) - i.position.w;
                if (_Kind < .5)
                {
                    float3 down = i.world - GetCameraPositionWS();
                    if (down.y < 0) behind = min(behind, (i.world.y - _ForestWater) / -down.y * far);
                    // Torn, slowly rolling wisps. Thickest just above the water.
                    float2 q = float2(c.x * 1.5 + own * 50, i.world.y * 1.6 + own * 9);
                    float wisp = Noise(q + float2(t * .06, -t * .02)) * .65 + Noise(q * 2.7 - float2(t * .09, 0)) * .35;
                    float shape = (1 - c.x * c.x) * (1 - c.x * c.x) * smoothstep(1, -.5, c.y) * smoothstep(-1, -.6, c.y) * smoothstep(.22, .8, wisp + .25 * (1 - abs(c.x)));
                    float alpha = shape * i.light * _Strength * _Color.a * saturate(behind / 1.6) * smoothstep(2.5, 15, far);
                    half3 color = lerp(unity_FogColor.rgb, _Color.rgb, clear);
                    return half4(color * alpha, alpha);
                }
                if (_Kind < 1.5)
                {
                    float r = length(c), glow = saturate(1 - r); glow *= glow;
                    float light = (smoothstep(.3, .12, r) * 2.6 + glow * glow * .9) * i.light * clear * saturate((far - .5) / 1.5);
                    return half4(_Color.rgb * (light * _Strength), 0);
                }
                float streak = .55 + .45 * Noise(float2(c.x * 3 + own * 30, own * 9 + t * .05));
                float across = 1 - c.x * c.x, along = smoothstep(-1, -.2, c.y) * smoothstep(1, .1, c.y);
                float3 view = normalize(i.world - GetCameraPositionWS());
                // Dust shines most when looking toward the sun.
                float facing = lerp(.3, 1, pow(saturate(dot(view, normalize(float3(_SunWay.x, _SunWay.y * .35, _SunWay.z)))), 2));
                float ray = across * across * along * streak * facing * i.light * saturate(behind / 2) * saturate((far - 2) / 6) * (.35 + .65 * clear) * smoothstep(75, 45, far);
                return half4(_Color.rgb * (ray * _Strength * _Color.a), 0);
            }
            ENDHLSL
        }
    }
}
