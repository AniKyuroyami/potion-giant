#ifndef PG_COMMON_INCLUDED
#define PG_COMMON_INCLUDED

// Small helpers shared by the surface shaders. Include after URP's Core.hlsl.

// Float globals set by the game (0 when nobody sets them).
float4 _PgWind;     // xyz = direction * strength in m/s, w = gust 0..1
float  _PgSnow;     // 0..1 snow lying on the ground

// Hash without sine (stable on phone GPUs).
float PgHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// Smooth value noise, 0..1, one cell per unit.
float PgNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float a = PgHash(i), b = PgHash(i + float2(1, 0));
    float c = PgHash(i + float2(0, 1)), d = PgHash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Tangent normal from its stored xy.
half3 PgUnpackXY(half2 rg, half strength)
{
    half2 xy = (rg * 2.0h - 1.0h) * strength;
    return half3(xy, sqrt(max(0.04h, 1.0h - saturate(dot(xy, xy)))));
}

half PgLuma(half3 c) { return dot(c, half3(0.299h, 0.587h, 0.114h)); }

#endif
