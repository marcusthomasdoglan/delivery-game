// Sways plants in the wind and grows moss on wood and stone. Included by ForestWind.shader in front of the URP Lit passes.
#ifndef FOREST_WIND_INCLUDED
#define FOREST_WIND_INCLUDED

float4 _WindShape; // Height where the sway starts and where it is full, then the same for the distance from the middle.
float4 _WindMove;  // Sway and flutter in metres.
float4 _Moss;      // Strength, height up to which moss climbs the sides, height up to which it lies on top.

// Height up to which the foot of a tree follows the ground, how far its middle is raised, one over the map size, samples per side.
float4 _RootShape;
TEXTURE2D(_GroundHeights); SAMPLER(sampler_GroundHeights);

float ForestHash(float3 p)
{
    p = frac(p * .3183099 + float3(.71, .113, .419)); p *= 17;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float ForestNoise(float3 x)
{
    float3 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(ForestHash(i), ForestHash(i + float3(1, 0, 0)), f.x), lerp(ForestHash(i + float3(0, 1, 0)), ForestHash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(ForestHash(i + float3(0, 0, 1)), ForestHash(i + float3(1, 0, 1)), f.x), lerp(ForestHash(i + float3(0, 1, 1)), ForestHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Bends the roots to the bumps under each of them. ForestDressing.Roots.cs does the same for the colliders.
void ForestRoots(inout float4 positionOS)
{
    if (_RootShape.x <= 0) return;
    float3 p = TransformObjectToWorld(positionOS.xyz);
    float height = positionOS.y + _RootShape.y;
    float follow = 1 - smoothstep(0, 1, height / _RootShape.x);
    height *= length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21)); // Metres.
    if (follow <= 0) return;
    float2 uv = (saturate(p.xz * _RootShape.z) * (_RootShape.w - 1) + .5) / _RootShape.w;
    float ground = SAMPLE_TEXTURE2D_LOD(_GroundHeights, sampler_GroundHeights, uv, 0).r;
    p.y += (ground - (p.y - height)) * follow;
    positionOS.xyz = TransformWorldToObject(p);
}

void ForestSway(inout float4 positionOS)
{
    ForestRoots(positionOS);
    if (_WindMove.x + _WindMove.y <= 0) return;
    float3 p = TransformObjectToWorld(positionOS.xyz), root = TransformObjectToWorld(float3(0, 0, 0));
    float bend = saturate((p.y - root.y - _WindShape.x) / (_WindShape.y - _WindShape.x));
    bend *= bend;
    if (_WindShape.w > 0) bend *= smoothstep(_WindShape.z, _WindShape.w, length(p.xz - root.xz));
    // Slow gusts roll over the map from one side. Each plant answers a little differently.
    const float2 wind = float2(.83, .56);
    float t = _Time.y, own = dot(root.xz, float2(1.31, 2.17));
    float gust = .5 + .5 * sin(dot(p.xz, wind) * .11 - t * .6 + 1.7 * sin(dot(p.xz, float2(-.56, .83)) * .05 + t * .13));
    float sway = (.3 + .7 * gust) * (.55 + .45 * sin(t * 1.45 + own));
    float3 flutter = float3(sin(t * 2.9 + p.x * 1.9 + p.y * 2.3), .6 * sin(t * 3.4 + p.z * 2.1 + p.x), sin(t * 2.6 + p.z * 1.7 - p.y * 1.9));
    float3 move = flutter * (_WindMove.y * (.35 + .65 * gust));
    move.xz += wind * (sway * _WindMove.x);
    move.y -= .25 * sway * _WindMove.x;
    positionOS.xyz = TransformWorldToObject(p + move * bend);
}

half3 ForestMoss(half3 albedo, float3 positionWS, half3 normalWS)
{
    if (_Moss.x <= 0) return albedo;
    float height = positionWS.y - TransformObjectToWorld(float3(0, 0, 0)).y;
    float broad = ForestNoise(positionWS * 1.3), fine = ForestNoise(positionWS * 9);
    float top = smoothstep(.25, .7, normalWS.y + (broad - .5) * .9) * (1 - smoothstep(_Moss.z * .7, _Moss.z, height));
    float side = smoothstep(.42, .62, broad + .32 * (1 - saturate(height / _Moss.y)) - .12) * (1 - smoothstep(_Moss.y * .55, _Moss.y, height + broad));
    float moss = saturate(max(top, side)) * smoothstep(.12, .42, fine + max(top, side) * .5) * _Moss.x;
    half3 deep = half3(.036, .062, .016), light = half3(.088, .155, .036);
    return lerp(albedo, lerp(deep, light, saturate(fine * .75 + normalWS.y * .3)), moss);
}
#endif
