// The realistic look that everything in the forest shares: photo surfaces, wet leaves, moss, and light that comes
// through leaves. Trees, plants, stones, the ground, the boat and the couriers all include this file.
#ifndef FOREST_LOOK_INCLUDED
#define FOREST_LOOK_INCLUDED

TEXTURE2D(_ForestBark); TEXTURE2D(_ForestBarkN); TEXTURE2D(_ForestMud); TEXTURE2D(_ForestMudN);
TEXTURE2D(_ForestStone); TEXTURE2D(_ForestStoneN); TEXTURE2D(_ForestPlank); TEXTURE2D(_ForestPlankN);
TEXTURE3D(_ForestGrain); // Four random numbers per cell. Its small versions fade to grey, so nothing shimmers far away.
SAMPLER(sampler_LinearRepeat_Aniso4);
float _ForestWater;      // Height of the river.
#ifndef FOREST_VEIL_TURN
#define FOREST_VEIL_TURN
float _VeilTurn; // While the see-through copies are drawn: 1 for all their leaves, 2 for the nearest ones.
#endif
#include "ForestHorizon.hlsl"

float4 Grain(float3 p) { float3 i = floor(p), f = frac(p); return SAMPLE_TEXTURE3D(_ForestGrain, sampler_LinearRepeat, (i + f * f * (3 - 2 * f) + .5) / 64); }

half3 ForestSky(float3 way)
{
    half s = saturate(dot(way, _ForestSun.xyz)), up = saturate(way.y);
    half3 c = lerp(ForestHaze(way), _ForestTop.rgb, smoothstep(0, .6, up));
    return c + max(0, _ForestGlow.rgb - _ForestLow.rgb) * pow(s, 8);
}

// A photo laid on from three sides, so nothing needs its own unwrapped picture. Sides that hardly show are skipped.
void ForestWrap(TEXTURE2D_PARAM(map, s), TEXTURE2D(bumps), float3 p, float scale, half strength, inout half3 normal, out half3 color)
{
    p *= scale; float3 dx = ddx(p) * .7, dy = ddy(p) * .7;
    half3 w = abs(normal); w *= w; w *= w; w /= w.x + w.y + w.z; w = max(0, w - .06); w /= w.x + w.y + w.z;
    half3 bend = 0; color = 0;
    [branch] if (w.x > 0) { color += SAMPLE_TEXTURE2D_GRAD(map, s, p.zy, dx.zy, dy.zy).rgb * w.x; half2 b = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(bumps, s, p.zy, dx.zy, dy.zy)).xy; bend += half3(0, b.y, b.x) * w.x; }
    [branch] if (w.y > 0) { color += SAMPLE_TEXTURE2D_GRAD(map, s, p.xz, dx.xz, dy.xz).rgb * w.y; half2 b = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(bumps, s, p.xz, dx.xz, dy.xz)).xy; bend += half3(b.x, 0, b.y) * w.y; }
    [branch] if (w.z > 0) { color += SAMPLE_TEXTURE2D_GRAD(map, s, p.xy, dx.xy, dy.xy).rgb * w.z; half2 b = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(bumps, s, p.xy, dx.xy, dy.xy)).xy; bend += half3(b.x, b.y, 0) * w.z; }
    normal = normalize(normal + bend * strength);
}

half3 ForestMute(half3 c, half s) { return max(0, lerp(dot(c, half3(.2126, .7152, .0722)).xxx, c, s)); }

struct ForestSurface
{
    half3 color, normal, glow;
    half rough, thin, shade, wet; // Roughness, how much light comes through, how open the spot is, and how much sky it mirrors.
};

half ForestGloss(half3 n, half3 v, half3 l, half rough)
{
    half3 h = normalize(v + l); float a = rough * rough, d = saturate(dot(n, h)); d = d * d * (a * a - 1) + 1;
    return min(24, a * a / (3.14 * d * d) * .25 / max(.1, saturate(dot(n, v)) + saturate(dot(n, l)))) * saturate(dot(n, l));
}

half3 ForestLight(ForestSurface s, float3 at, float4 screen)
{
    half3 v = GetWorldSpaceNormalizeViewDir(at); half3 n = s.normal;
    InputData inputData = (InputData)0; inputData.positionWS = at; inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(screen);
    half open = s.shade, sunny = 1;
    #if defined(_SCREEN_SPACE_OCCLUSION)
    AmbientOcclusionFactor corners = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV); open *= corners.indirectAmbientOcclusion; sunny = corners.directAmbientOcclusion;
    if (_VeilTurn > .5) { open = s.shade * .7; sunny = .9; } // The corners in that picture are those of what stands behind.
    #endif
    Light sun = GetMainLight(TransformWorldToShadowCoord(at), at, half4(1, 1, 1, 1));
    // Real shadows end at some distance. From there on, whatever stands low counts as standing under the trees.
    half lit = min(sun.shadowAttenuation, lerp(1, smoothstep(6, 32, at.y - _ForestWater) * .6 + .1, GetMainLightShadowFade(at))) * sunny;
    half l = saturate(dot(n, sun.direction)); half3 light = sun.color * lit;
    half3 round = max(0, lerp(SampleSH(n), SampleSH(half3(0, 1, 0)), s.thin * .6)); // Leaves let the light of the sky through as well.
    half3 c = s.color * (light * l + round * open);
    // Leaves glow yellow-green where the sun is behind them.
    half behind = saturate(dot(-v, sun.direction)); c += s.color * half3(1.35, 1.5, .35) * light * (s.thin * (behind * behind * behind + .22) * (1 - l) * .6);
    c += light * (ForestGloss(n, v, sun.direction, s.rough) * .35);
    half edge = 1 - saturate(dot(n, v)); half2 e = edge * edge; half fresnel = .04 + .96 * e.x * e.y * edge * (1 - s.rough);
    c += ForestSky(reflect(-v, n)) * (fresnel * open * .45 * (1 - s.rough) * s.wet * _ForestSun.w);
    #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light lamp = GetAdditionalLight(lightIndex, at, half4(1, 1, 1, 1)); float near = lamp.distanceAttenuation;
        // A lamp in the hand would burn out what is right beside it and leave the rest black. This evens it out like an eye does.
        half3 power = lamp.color * (near * 4 / (1 + near * 2.1) * lamp.shadowAttenuation); half a = saturate(dot(n, lamp.direction));
        c += power * (s.color * (a + s.thin * .18 * (1 - a)) * lerp(1, open, .5) + ForestGloss(n, v, lamp.direction, s.rough) * .3);
    LIGHT_LOOP_END
    #endif
    c += s.glow;
    return BlendDistanceFog(c, screen);
}
#endif
