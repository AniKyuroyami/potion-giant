// The rolling cloud ceiling: a shallow dome that moves with the camera, with clouds fixed to the world so they drift
// overhead. Thin cover leaves holes to the sky behind; full cover is a closed, dark, rolling lid.
// Lightning lights the clouds from inside around the place it strikes.
// Texture: R = big billows, G = medium billows, B = wisps. uv.x of the mesh = 0 in the middle, 1 at the rim.
// Globals read: _PgFlash (rgb, strength in a), _PgFlashPos (xyz, radius in w), both set by WeatherSystem.
Shader "PotionGiant/WeatherClouds"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Cloud noise", 2D) = "gray" {}
        _Scale ("Size of the big billows (m), of the small ones (m)", Vector) = (420, 150, 0, 0)
        _Toon ("Stepped shading", Range(0, 1)) = 0.45
        // Driven by WeatherVeil
        _LightColor ("Lit parts", Color) = (0.72, 0.75, 0.80, 1)
        _DarkColor ("Thick parts", Color) = (0.45, 0.49, 0.56, 1)
        _Cover ("Cover", Range(0, 1)) = 0.8
        _Drift ("Drift of both layers, in texture units", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-200" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeatherClouds"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LightColor;
                half4 _DarkColor;
                float4 _Scale;
                float4 _Drift;
                half _Toon;
                half _Cover;
            CBUFFER_END

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            half4 _PgFlash;
            float4 _PgFlashPos;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half rim : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.uv = float4(p.xz / max(_Scale.x, 1.0) + _Drift.xy, p.zx / max(_Scale.y, 1.0) + _Drift.zw);
                o.rim = (half)v.uv.x;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half big = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).r;
                half2 small = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.zw + (big - 0.5) * 0.12).gb;
                half d = big * 0.60 + small.x * 0.28 + small.y * 0.12;

                // Cover 1 closes every gap, cover 0 leaves nothing.
                half gap = 1.0 - _Cover * 1.25;
                half alpha = smoothstep(gap, gap + 0.22, d);

                // Thick parts are dark underneath, thin parts let the light through. A few soft steps keep it painted.
                half shade = saturate((d - 0.25) * 1.55);
                half stepped = (floor(shade * 4.0) + smoothstep(0.30, 0.70, frac(shade * 4.0))) * 0.25;
                shade = lerp(shade, stepped, _Toon);
                half3 col = lerp(_LightColor.rgb, _DarkColor.rgb, shade);

                // Lightning inside the clouds: a hot spot, with the thin parts glowing most.
                float2 toFlash = i.positionWS.xz - _PgFlashPos.xz;
                half near = (half)saturate(1.0 - dot(toFlash, toFlash) / max(_PgFlashPos.w * _PgFlashPos.w, 1.0));
                col += _PgFlash.rgb * (_PgFlash.a * (0.10 + 1.15 * near * near) * (1.15 - shade * 0.75));

                // Into the haze near the horizon, so the rim is never seen.
                half haze = smoothstep(0.40, 0.95, i.rim);
                col = lerp(col, unity_FogColor.rgb, haze);
                alpha *= 1.0 - smoothstep(0.86, 1.0, i.rim);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
