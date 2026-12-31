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
    // Each clump bends about its root. Keep the tips level and break up travelling waves.
    if (_WindMove.z > .5)
    {
        float phase = frac(sin(own) * 4375.13) * 6.283;
        float lean = sin(t * (1.3 + .11 * phase) + phase);
        p.xz += bend * (wind * (_WindMove.x * (.35 + .65 * lean))
            + float2(-.56,.83) * (_WindMove.y * sin(t * 3.1 + phase)));
        positionOS.xyz = TransformWorldToObject(p);
        return;
    }
    float gust = .5 + .5 * sin(dot(p.xz, wind) * .11 - t * .6 + 1.7 * sin(dot(p.xz, float2(-.56, .83)) * .05 + t * .13));
    float sway = (.3 + .7 * gust) * (.55 + .45 * sin(t * 1.45 + own));
    float3 flutter = float3(sin(t * 2.9 + p.x * 1.9 + p.y * 2.3), .6 * sin(t * 3.4 + p.z * 2.1 + p.x), sin(t * 2.6 + p.z * 1.7 - p.y * 1.9));
    float3 move = flutter * (_WindMove.y * (.35 + .65 * gust));
    move.xz += wind * (sway * _WindMove.x);
    move.y -= .25 * sway * _WindMove.x;
    positionOS.xyz = TransformWorldToObject(p + move * bend);
}

#ifdef UNIVERSAL_LIGHTING_INCLUDED
float4 _Detail;
TEXTURE2D(_BarkMap); SAMPLER(sampler_BarkMap);
TEXTURE2D(_LeafMap); SAMPLER(sampler_LeafMap);

// Paints bark, rock and leaves over the plain colors of the models: clean shapes in a few tones, cool in the cracks and warm on the
// edges, never a photo. Returns how much of the point is leaf.
float ForestSurface(inout InputData data, inout SurfaceData surface, float2 uv)
{
    float far = distance(data.positionWS, GetCameraPositionWS()), near = 1 - smoothstep(35, 60, far);
    float3 root = TransformObjectToWorld(float3(0, 0, 0)); float own = ForestHash(floor(root * 3.1) * .37 + .5);
    // The models paint wood brown and leaves green in one picture.
    float leaf = _Detail.z > 1.5 ? 1 : _Detail.z > .5 ? smoothstep(-.004, .008, surface.albedo.g - surface.albedo.r) : 0, wood = _Detail.x * (1 - leaf);
    float3 normal = data.normalWS;
    if (wood > .01)
    {
        // In metres along the model's own axes, so the grain follows the trunk and never swims.
        float3 size = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
        float3 q = TransformWorldToObject(data.positionWS) * size / _Detail.y, n = normalize(TransformWorldToObjectDir(normal));
        if (_Detail.w > 1.5) { q = q.xzy; n = n.xzy; } else if (_Detail.w > .5) { q = q.yxz; n = n.yxz; }
        float3 share = pow(abs(n), 5); share /= share.x + share.y + share.z;
        // Roots lie: low and far from the middle of a tree the grain runs outwards.
        float away = length(q.xz) + .001; float2 out2 = q.xz / away, flat2 = normalize(n.xz + 1e-4);
        float lying = _Detail.w < .5 ? smoothstep(1.1, .5, q.y / away) : 0, flank = lying * smoothstep(.35, .75, abs(out2.x * flat2.y - out2.y * flat2.x)), turn = smoothstep(.6, .8, abs(out2.x));
        float2 d = float2(q.y, away) + own, e = q.zx + .37;
        q.y += own * 7; float2 a = q.zy + own, b = q.xy + .37, c = q.xz;
        half4 x = SAMPLE_TEXTURE2D(_BarkMap, sampler_BarkMap, a), y = SAMPLE_TEXTURE2D(_BarkMap, sampler_BarkMap, c), z = SAMPLE_TEXTURE2D(_BarkMap, sampler_BarkMap, b);
        half4 v = SAMPLE_TEXTURE2D(_BarkMap, sampler_BarkMap, d), w = SAMPLE_TEXTURE2D(_BarkMap, sampler_BarkMap, e);
        // Cut ends of logs show rings.
        half cut = _Detail.w > .5 ? smoothstep(.55, .8, share.y) : 0, ring = .5 + .5 * sin(away * _Detail.y * 75 + 2 * sin(out2.x * 3 + own * 6));
        half4 paint = lerp(lerp(x * share.x + z * share.z, v * (share.x + share.z), flank) + lerp(y, w, turn) * share.y, half4(.5, .5, .55 + .35 * ring, .62), cut);
        half crack = 1 - smoothstep(.14, .5, paint.a), edge = smoothstep(.55, .85, paint.a);
        half3 tone = surface.albedo * lerp(.72, 1.42, paint.b) * lerp(half3(1, 1, 1), half3(1.16, 1.07, .92), edge);
        surface.albedo = lerp(surface.albedo, lerp(tone, surface.albedo * half3(.3, .3, .42), crack), wood);
        surface.occlusion *= 1 - .55 * crack * wood; surface.smoothness = lerp(surface.smoothness, .08, wood);
        if (near > 0)
        {
            x.rg -= .5; y.rg -= .5; z.rg -= .5; v.rg -= .5; w.rg -= .5;
            float3 bump = lerp(float3(0, x.g, x.r) * share.x + float3(z.r, z.g, 0) * share.z, float3(out2.x * v.g, v.r, out2.y * v.g) * (share.x + share.z), flank)
                + lerp(float3(y.r, 0, y.g), float3(w.g, 0, w.r), turn) * share.y;
            bump *= 1 - cut;
            if (_Detail.w > 1.5) bump = bump.xzy; else if (_Detail.w > .5) bump = bump.yxz;
            normal = normalize(normal + TransformObjectToWorldDir(bump, false) / max(.001, size.y) * (2.2 * wood * near));
        }
    }
    if (leaf > .01)
    {
        half gray = dot(surface.albedo, half3(.3, .59, .11));
        half3 fresh = max(0, lerp(gray.xxx, surface.albedo, 1.22)) * (1.12 + .3 * (own - .5)); fresh.r *= .92 + .32 * own; fresh.b *= .84;
        float veins = 0, spots = .5; float2 slope = 0;
        if (_Detail.z > 1.5)
        {
            // Blades: across in eight columns. One light rib, one side of the blade a tone darker.
            float x = uv.x * 8, side = (frac(x) - .5) * 2.2, soft = fwidth(x) * 2.2 + .001;
            veins = 1 - smoothstep(.05, .1 + soft, abs(side)); spots = lerp(.35, .7, smoothstep(-soft, soft, side)); fresh *= lerp(.82, 1.2, saturate(uv.y));
            slope.x = -side * .3 * (1 - smoothstep(.4, 1.2, soft));
        }
        else
        {
            half4 map = SAMPLE_TEXTURE2D(_LeafMap, sampler_LeafMap, uv * 17); veins = smoothstep(.62, .9, map.b); spots = map.b; slope = (map.rg - .5) * 1.2;
        }
        fresh = fresh * (1 + .35 * veins) * lerp(.82, 1.18, spots) + half3(.012, .018, .003) * veins;
        surface.albedo = lerp(surface.albedo, fresh, leaf);
        surface.smoothness = lerp(surface.smoothness, .22, leaf);
        if (near > 0)
        {
            // The directions of the picture on the surface, from its slope on the screen.
            float3 px = ddx(data.positionWS), py = ddy(data.positionWS); float2 ux = ddx(uv), uy = ddy(uv);
            float3 qx = cross(py, normal), qy = cross(normal, px), t = qx * ux.x + qy * uy.x, b = qx * ux.y + qy * uy.y; float size = max(dot(t, t), dot(b, b));
            if (size > 1e-20) normal = normalize(normal + (t * slope.x + b * slope.y) * (rsqrt(size) * .75 * leaf * near));
        }
    }
    data.normalWS = normal;
    return leaf;
}

// Sunlight that comes through thin leaves from behind.
half3 ForestGlow(InputData data, half3 albedo, float leaf)
{
    if (leaf < .01) return 0;
    Light sun = GetMainLight(data.shadowCoord, data.positionWS, data.shadowMask);
    float through = saturate(-dot(data.normalWS, sun.direction) * .7 + .3), toward = pow(saturate(dot(data.viewDirectionWS, -sun.direction)), 4);
    return albedo * half3(1.25, 1.35, .35) * sun.color * (sun.distanceAttenuation * sun.shadowAttenuation * leaf * through * (.42 + 1.1 * toward));
}
#endif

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
