// Sky for the rainforest: a gradient that meets the fog, the glow of a low sun, a thin crescent moon and stars.
Shader "DeliveryGame/ForestSky"
{
    Properties
    {
        _Top ("Top", Color) = (.4,.5,.6,1)
        _Horizon ("Horizon", Color) = (.5,.6,.6,1)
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
            half4 _Top, _Horizon, _Sun;
            float4 _SunDirection, _MoonDirection;
            half _Moon, _Stars;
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
            half4 Frag(Varyings i) : SV_Target
            {
                float3 view = normalize(i.view);
                float up = saturate(view.y);
                half3 color = lerp(_Horizon.rgb, _Top.rgb, smoothstep(0, .55, up));
                float toSun = saturate(dot(view, _SunDirection.xyz));
                color += _Sun.rgb * (pow(toSun, 6) * .22 + pow(toSun, 60) * .35 + smoothstep(.9994, .9997, toSun) * 3);

                // Moon, measured in radians around its center. The dark side is a second disc cut out of the first.
                float3 moon = _MoonDirection.xyz, side = normalize(cross(float3(0,1,0), moon)), over = cross(moon, side);
                float2 at = float2(dot(view, side), dot(view, over));
                float front = step(0, dot(view, moon)), size = .034;
                float edge = max(fwidth(at.x) + fwidth(at.y), .0004);
                float lit = smoothstep(size + edge, size - edge, length(at)) *
                    smoothstep(size * .97 - edge, size * .97 + edge, length(at + float2(size * .22, -size * .06)));
                float halo = exp(-length(at) / .07) * .05 + exp(-length(at) / .3) * .018;
                float disc = smoothstep(size + edge, size - edge, length(at));

                float3 cell = view * 190; float3 id = floor(cell);
                float star = step(.9965, Hash(id)) * smoothstep(.42, .05, length(frac(cell) - .5)) * (.25 + .75 * Hash(id + 7));
                color += star * _Stars * smoothstep(.05, .4, up) * (1 - disc) * .5;
                color += (lit * half3(.95, .92, .84) + halo * half3(.8, .85, 1)) * _Moon * front;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
