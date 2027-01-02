// Sways plants in the wind, grows moss on wood and stone, and decides what each thing is made of.
#ifndef FOREST_WIND_INCLUDED
#define FOREST_WIND_INCLUDED

float4 _WindShape; // Height where the sway starts and where it is full, then the same for the distance from the middle.
float4 _WindMove;  // Sway and flutter in metres.
float4 _Moss;      // Strength, height up to which moss climbs the sides, height up to which it lies on top.
float _Skin;       // 0 plain, 1 tree, 2 plant, 3 carpet, 4 stone, 5 dead wood, 6 moss, 7 bamboo, 8 liana.

// Bushes fade the closer their leaves are to the eye, whichever bush they belong to. x is 1 for what fades and 2 for its see-through copy.
float4 _SeeThrough;
float4 _Veil;    // Metres at which leaves are faintest and at which they are solid, and how solid they still are. Grows with how deep the eye is in the brush.
#ifndef FOREST_VEIL_TURN
#define FOREST_VEIL_TURN
float _VeilTurn; // While the see-through copies are drawn: 1 for all their leaves, 2 for the nearest ones.
#endif
// Right in front of the face nothing is left, so that no leaf ever covers the whole screen.
float ForestVeil(float3 p)
{
    float away = distance(p, _WorldSpaceCameraPos);
    return lerp(_Veil.z, 1, smoothstep(_Veil.x, _Veil.y, away)) * smoothstep(.45, 1.4, away);
}
// The solid part of a bush is drawn as usual, the rest by its copy. They meet exactly where the fading starts. Below zero nothing is drawn.
float ForestPart(float3 p)
{
    if (_SeeThrough.x <= 0) return 1;
    float solid = distance(p, _WorldSpaceCameraPos) - _Veil.y;
    return _SeeThrough.x < 1.5 ? solid : _VeilTurn > .5 ? -solid : -1;
}

// Height up to which the foot of a tree follows the ground, how far its middle is raised, one over the map size, samples per side.
float4 _RootShape;
TEXTURE2D(_GroundHeights); SAMPLER(sampler_GroundHeights);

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

// Low plants lie down around the feet of players. Where somebody stands, and how far around. CourierAnimator.Own.cs fills this in.
float4 _ForestFeet[8];
void ForestTread(inout float4 positionOS)
{
    if (_Skin < 1.5 || _Skin > 3.5 || _ForestFeet[0].w + _ForestFeet[2].w + _ForestFeet[4].w + _ForestFeet[6].w <= 0) return;
    float3 p = TransformObjectToWorld(positionOS.xyz), root = TransformObjectToWorld(float3(0, 0, 0)); float pressed = 0; float2 aside = 0;
    for (int i = 0; i < 8; i++)
    {
        float4 foot = _ForestFeet[i]; float2 off = p.xz - foot.xz; float far = length(off);
        if (foot.w <= 0 || far > foot.w || abs(root.y - foot.y) > 1.3) continue;
        float press = 1 - smoothstep(foot.w * .45, foot.w, far); pressed = max(pressed, press); aside += off / max(far, .06) * press;
    }
    if (pressed <= 0) return;
    float up = max(0, p.y - root.y); pressed *= 1 - smoothstep(.8, 1.5, up);
    p.y -= pressed * up * .86; p.xz += aside * (min(up, .5) * .45 * (1 - smoothstep(.8, 1.5, up)));
    positionOS.xyz = TransformWorldToObject(p);
}

void ForestWave(inout float4 positionOS)
{
    ForestTread(positionOS);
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
void ForestSway(inout float4 positionOS) { ForestRoots(positionOS); ForestWave(positionOS); }

#ifdef FOREST_LOOK_INCLUDED
half ForestMoss(float3 p, half up, float height, float broad, float fine)
{
    if (_Moss.x <= 0) return 0;
    float top = smoothstep(.25, .7, up + (broad - .5) * .9) * (1 - smoothstep(_Moss.z * .7, _Moss.z, height));
    float side = smoothstep(.42, .62, broad + .32 * (1 - saturate(height / _Moss.y)) - .12) * (1 - smoothstep(_Moss.y * .55, _Moss.y, height + broad));
    return saturate(max(top, side)) * smoothstep(.12, .42, fine + max(top, side) * .5) * _Moss.x;
}

// "p" is where the point would be without wind, so that nothing crawls over a swaying plant.
ForestSurface ForestSkin(half3 a, half3 n, float3 p, float height, half own)
{
    ForestSurface s; s.glow = 0; s.thin = 0; s.shade = 1; s.wet = 1; s.rough = .8;
    int skin = (int)(_Skin + .5); half3 round = n;
    float broad = Grain(p * .7).x, patches = Grain(p * 1.3).y;
    half moss = ForestMoss(p, n.y, height, patches, Grain(p * 9).z);
    half leaf = skin == 2 || skin == 3 ? 1 : skin == 1 || skin == 8 ? smoothstep(-.005, .02, a.g - a.r * .98) * (1 - moss) : 0;
    [branch] if (leaf < .5 && skin > 0 && skin != 6)
    {
        half3 photo;
        if (skin == 4)
        {
            ForestWrap(TEXTURE2D_ARGS(_ForestStone, sampler_LinearRepeat_Aniso4), _ForestStoneN, p, .5, 1.1, n, photo);
            a = lerp(photo * .75, half3(.055, .085, .015) * (.4 + 1.2 * Grain(p * 14).x), moss * .8); s.rough = .6;
        }
        else
        {
            half scale = skin == 5 ? .55 : .38, deep = skin == 7 ? .2 : 1.3;
            ForestWrap(TEXTURE2D_ARGS(_ForestBark, sampler_LinearRepeat_Aniso4), _ForestBarkN, p * float3(1, .8, 1), scale, deep, n, photo);
            a = skin == 7 ? lerp(a * .9, photo * .3, .25) : skin == 8 ? photo * half3(.45, .40, .28) : photo * lerp(half3(.62, .50, .40), half3(.42, .40, .36), broad);
            half fuzz = saturate(moss * 1.1 + (skin == 7 ? 0 : smoothstep(.6, .8, broad + round.y * .25) * .45));
            float4 tuft = Grain(p * 38);
            a = lerp(a, half3(.058, .082, .014) * (.35 + 1.3 * tuft.x), fuzz); n = normalize(n + (tuft.yzw - .5) * (fuzz * .7)); s.rough = skin == 7 ? .5 : .75;
        }
    }
    else if (skin == 6)
    {
        float4 tuft = Grain(p * 38); a = half3(.058, .082, .014) * (.35 + 1.3 * tuft.x) * (.7 + .6 * patches); n = normalize(n + (tuft.yzw - .5) * .9); s.rough = .85; s.thin = .3;
    }
    else if (skin > 0)
    {
        // Muted greens, some leaves older than others, wet and slightly bumpy.
        float4 fine = Grain(p * 21); half old = smoothstep(.62, .85, Grain(p * 2.3 + own * 9).x);
        a = ForestMute(a, .72) * half3(1.02, .92, .62) * lerp(.65, 1.35, own); a = lerp(a, a * half3(1.5, 1.12, .5), old * .35);
        a *= 1 + .9 * saturate(1 - dot(a, half3(.2126, .7152, .0722)) / .05); // Nothing is pitch black by itself.
        a *= .72 + .5 * Grain(p * float3(26, 9, 26)).x; a = lerp(a, half3(.10, .065, .028), smoothstep(.76, .9, Grain(p * 6).y) * .25);
        if (skin == 3) a *= .68; // It lies in the full sun and would bleach.
        n = normalize(n + (fine.xyz - .5) * .7); s.rough = skin == 3 ? .95 : .42; s.thin = 1; s.wet = skin == 3 ? .12 : 1; // The carpet has made-up normals that all point up.
    }
    s.color = a; s.normal = n; return s;
}
#endif
#endif
