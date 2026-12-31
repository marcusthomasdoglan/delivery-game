// The color of the air in every direction. The sky and the haze on far trees both use it, so one melts into the other.
#ifndef FOREST_HORIZON_INCLUDED
#define FOREST_HORIZON_INCLUDED
half4 _ForestTop, _ForestLow, _ForestGlow; // Sky overhead, haze away from the sun, haze toward the sun.
half4 _ForestShine;      // Light of the sun itself.
float4 _ForestSun;       // Way to the sun or moon, and how much of the sky mirrors on wet things.
float4 _ForestMoon;      // Way to the moon, and how strong it shines.

half3 ForestHaze(float3 way) { half s = saturate(dot(way, _ForestSun.xyz)); return lerp(_ForestLow.rgb, _ForestGlow.rgb, s * s); }
// How much of the open sky shows through the haze. The haze stands high, so that is only far up.
half ForestClear(float up) { return smoothstep(0, .85, up) * (1 - .5 * exp(-up * 7)); }
half3 ForestShine(float3 way)
{
    float moon = length(way - _ForestMoon.xyz);
    return _ForestShine.rgb * (pow(saturate(dot(way, _ForestSun.xyz)), 8) * .4) + half3(.5, .72, 1) * ((exp(-moon / .07) * .05 + exp(-moon / .3) * .014) * _ForestMoon.w);
}
half3 ForestAir(float3 way) { return lerp(ForestHaze(way), _ForestTop.rgb, ForestClear(saturate(way.y))) + ForestShine(way); }
#endif
