// Butterflies, fish and birds. Every vertex knows the spot its animal belongs to, so a whole group is one still mesh
// and all movement is worked out here. Only the moment a flock of birds takes off comes from outside.
Shader "Delivery Game/Forest Life"
{
    Properties
    {
        _Kind ("0 butterflies, 1 fish, 2 birds", Float) = 0
        _Strength ("Size, 0 hides them", Float) = 1
        _Since ("Seconds since the birds took off, below 0 while they sit", Float) = -1
        _Away ("Where the birds fly", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Away;
        float _Kind, _Strength, _Since;
        CBUFFER_END

        struct Attributes
        {
            float4 middle : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            float4 shape : TEXCOORD0; // Place on the animal in metres, x right, z forward; then its own random number.
            float4 life : TEXCOORD1;  // Its direction, how far it roams, and the body part.
        };
        struct Varyings
        {
            float4 position : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            half3 color : TEXCOORD2;
        };

        float3 Wander(float t, float a, float reach)
        {
            return reach * float3(sin(t * .43 + a) + .4 * sin(t * 1.27 + a * 1.7), .32 * sin(t * .9 + a * 2) + .1 * sin(t * 3.1 + a), cos(t * .37 + a * 1.3) + .4 * cos(t * 1.11 + a));
        }
        float Rand(float x) { return frac(sin(x * 12.9898) * 43758.5453); }
        void Pitch(inout float3 v, float angle) { float s, c; sincos(angle, s, c); v = float3(v.x, v.y * c + v.z * s, v.z * c - v.y * s); }

        Varyings Vert(Attributes v)
        {
            float t = _Time.y, own = v.shape.w, a = own * 90, reach = v.life.z, part = v.life.w;
            float3 l = v.shape.xyz, n = v.normal, at = v.middle.xyz, way = float3(v.life.x, 0, v.life.y), front = way;
            if (_Kind < .5)
            {
                float3 here = Wander(t, a, reach); at += here;
                front = Wander(t + .12, a, reach) - here; front.y *= .5; front = normalize(front + way * .0001);
                // Quick beats, and now and then a short glide.
                float beat = sin(t * (13 + 5 * own) + a), glide = smoothstep(.3, .75, sin(t * .7 + a * 2.3)), s, c;
                sincos(lerp(beat * .95 + .3, .4 + .08 * beat, glide), s, c);
                n = part > .5 ? float3(-sign(l.x) * s, c, 0) : n;
                if (part > .5) l = float3(l.x * c, abs(l.x) * s, l.z);
                at.y -= beat * .015 * (1 - glide);
                l *= saturate(_Strength) * clamp(distance(at, GetCameraPositionWS()) / 14, 1, 1.7);
            }
            else if (_Kind < 1.5)
            {
                // Laps along the current; the tail beats.
                float turn = a + t * (.35 + .35 * own) / reach * (own > .5 ? 1 : -1), s, c; sincos(turn, s, c);
                float3 side = float3(way.z, 0, -way.x);
                at += way * (c * reach) + side * (s * reach * .3); at.y += .03 * sin(t * .8 + a);
                front = normalize((way * -s + side * (c * .3)) * (own > .5 ? 1 : -1));
                l.x += sin(t * 7 + a) * .24 * part;
            }
            else
            {
                float since = _Since - own * .45, gone = max(0, since), fly = _Since < 0 ? 0 : smoothstep(0, .3, since);
                // On the ground they turn now and then, and peck.
                float k = t * .33 + a, turn = lerp(Rand(floor(k)), Rand(floor(k) + 1), smoothstep(.86, 1, frac(k))) * 1.7 - .85, s, c; sincos(turn, s, c);
                float3 sit = float3(way.x * c + way.z * s, 0, way.z * c - way.x * s);
                float q = frac(t * .19 + own * 13.7), peck = smoothstep(0, .06, q) * smoothstep(.34, .28, q) * (.75 + .25 * sin(t * 11));
                sincos((own - .5) * 1.5, s, c); float3 dir = float3(_Away.x * c + _Away.z * s, 0, _Away.z * c - _Away.x * s);
                if (part > .5 && part < 1.5)
                {
                    float w = abs(l.x), o = sign(l.x), up, out_; sincos(sin(t * 21 + a) * .95 + .15, up, out_);
                    float3 open = float3(o * w * out_, l.y + w * up, l.z), shut = float3(o * (.132 - .09 * w), l.y - w * .16, l.z * .8 - w * .72 + .03);
                    n = normalize(lerp(float3(o, .35, 0), float3(-o * up, out_, 0), fly)); l = lerp(shut, open, fly);
                }
                float legs = step(1.5, part);
                float tilt = lerp(.62 - 1.25 * peck, .3, fly) * (1 - legs);
                Pitch(l, tilt); Pitch(n, tilt);
                l.y = lerp(l.y, .02, fly * legs);
                front = normalize(lerp(sit, dir, fly) + float3(0, 0, .0001));
                at += dir * (6.2 * gone * gone / (gone + .5)) + float3(0, 3.9 * gone * gone / (gone + .35) + .03 * sin(t * 21 + a + 2) * fly, 0);
                at += float3(dir.z, 0, -dir.x) * (sin(gone * 1.4 + a) - sin(a)) * .5 * saturate(gone);
                l *= saturate(_Strength);
            }
            float3 right = normalize(float3(front.z, 0, -front.x)), top = cross(front, right);
            Varyings o;
            o.world = at + right * l.x + top * l.y + front * l.z;
            o.normal = right * n.x + top * n.y + front * n.z;
            o.position = TransformWorldToHClip(o.world);
            o.color = v.color.rgb;
            return o;
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            half4 Frag(Varyings i, bool toward : SV_IsFrontFace) : SV_Target
            {
                float3 view = GetCameraPositionWS() - i.world; float far = length(view);
                float3 n = normalize(i.normal); if (dot(n, view) < 0) n = -n;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                float round = dot(n, sun.direction), thin = _Kind < .5 ? .5 + .5 * abs(round) : saturate(round * .7 + .3);
                half3 light = SampleSH(n) * 1.15 + sun.color * (sun.shadowAttenuation * thin);
                #if defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0; inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.position); inputData.positionWS = i.world;
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light lamp = GetAdditionalLight(lightIndex, i.world, half4(1,1,1,1));
                    light += lamp.color * (lamp.distanceAttenuation * lamp.shadowAttenuation * saturate(dot(n, lamp.direction) * .7 + .3));
                LIGHT_LOOP_END
                #endif
                // Backs catch more light than bellies, also in the shade.
                if (_Kind > .5) light *= .62 + .5 * smoothstep(-.7, .9, n.y) + .22 * pow(1 - saturate(dot(n, view / far)), 3);
                float fog = far * unity_FogParams.x;
                return half4(lerp(unity_FogColor.rgb, i.color * light, saturate(exp2(-fog * fog))), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return i.position.z; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal); if (dot(n, GetCameraPositionWS() - i.world) < 0) n = -n;
                return half4(n, 0);
            }
            ENDHLSL
        }
    }
}
