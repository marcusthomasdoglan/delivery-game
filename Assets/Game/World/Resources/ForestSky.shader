// Sky for the rainforest: a gradient that meets the fog, the glow of a low sun, a thin crescent moon and stars.
Shader "DeliveryGame/ForestSky"
{
    Properties
    {
        _Top ("Top", Color) = (.4,.5,.6,1)
        _Clouds ("Clouds", Range(0,1)) = 0
        _Sun ("Sun glow", Color) = (0,0,0,1)
        _SunDirection ("Sun direction", Vector) = (0,1,0,0)
        _MoonDirection ("Moon direction", Vector) = (0,1,0,0)
        _Moon ("Moon", Range(0,1)) = 0
        _Stars ("Stars", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            #include "ForestHorizon.hlsl"
            half4 _Top, _Sun;
            float4 _SunDirection, _MoonDirection;
            half _Moon, _Stars, _Clouds;
            struct Varyings { float4 position : SV_POSITION; float3 view : TEXCOORD0; };
            Varyings Vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(vertex);
                o.view = vertex.xyz;
                return o;
            }
            float Hash(float3 p)
            {
                p = frac(p * .1031); p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i.xyy), Hash(float3(i.x + 1, i.yy)), f.x), lerp(Hash(float3(i.x, i.yy + 1)), Hash(float3(i.x + 1, i.yy + 1)), f.x), f.y);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 view = normalize(i.view);
                float up = saturate(view.y);
                float toSun = saturate(dot(view, _SunDirection.xyz)); half3 haze = ForestHaze(view), color = _Top.rgb;
                if (_Clouds > 0)
                {
                    float2 c = view.xz / (up + .15) * 1.1 + 3; float cloud = 0, part = .5;
                    for (int k = 0; k < 4; k++) { cloud += part * Noise(c); c = c * 2.03 + 17; part *= .5; }
                    color = lerp(color, haze * 1.15, smoothstep(.36, .72, cloud) * .85 * _Clouds);
                }
                color = lerp(haze, color, ForestClear(up)) + ForestShine(view);
                color += _Sun.rgb * (pow(toSun, 90) * 1.6 + smoothstep(.9994, .9997, toSun) * 6);

                // Moon, measured in radians around its center. The dark side is a second disc cut out of the first.
                float3 moon = _MoonDirection.xyz, side = normalize(cross(float3(0,1,0), moon)), over = cross(moon, side);
                float2 at = float2(dot(view, side), dot(view, over));
                float front = step(0, dot(view, moon)), size = .034;
                float edge = max(fwidth(at.x) + fwidth(at.y), .0004);
                float lit = smoothstep(size + edge, size - edge, length(at)) *
                    smoothstep(size * .97 - edge, size * .97 + edge, length(at + float2(size * .22, -size * .06)));
                float disc = smoothstep(size + edge, size - edge, length(at));

                float3 cell = view * 190; float3 id = floor(cell);
                float star = step(.9965, Hash(id)) * smoothstep(.42, .05, length(frac(cell) - .5)) * (.25 + .75 * Hash(id + 7));
                color += star * _Stars * smoothstep(.05, .4, up) * (1 - disc) * .5;
                color += lit * half3(.95, .92, .84) * _Moon * front;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
