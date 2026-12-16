// The front of a sandstorm: a towering, boiling wall of dust that closes in on the camera from upwind while the
// forecast counts down. An open arc of unit radius and unit height around the camera, scaled by WeatherVeil.
// Texture: R = big billows, G = medium billows, B = wisps. uv = (way around 0..1, height 0..1).
// Globals read: _PgWeatherLight (set by WeatherSystem).
Shader "PotionGiant/WeatherWall"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Cloud noise", 2D) = "gray" {}
        _LightColor ("Lit dust", Color) = (0.93, 0.68, 0.40, 1)
        _DarkColor ("Shaded dust", Color) = (0.52, 0.32, 0.16, 1)
        // Driven by WeatherVeil: x = opacity, y = distance (m), z = time
        _Wall ("State", Vector) = (1, 150, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-100" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeatherWall"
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
                float4 _Wall;
            CBUFFER_END

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            half4 _PgWeatherLight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float2 around : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                // Boils upwards and forwards.
                o.uv = float4(v.uv.x * 5.0 + _Wall.z * 0.020, v.uv.y * 1.05 - _Wall.z * 0.055,
                              v.uv.x * 11.0 - _Wall.z * 0.035, v.uv.y * 2.10 - _Wall.z * 0.120);
                o.around = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half big = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).r;
                half2 small = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.zw + (big - 0.5) * 0.15).gb;
                half d = big * 0.55 + small.x * 0.35 + small.y * 0.10;

                half h = (half)i.around.y;
                half top = smoothstep(0.0, 0.16, (1.0 - h) * 0.95 - 0.38 + d * 0.55);       // torn upper edge
                half ends = smoothstep(0.0, 0.16, (half)i.around.x) * smoothstep(1.0, 0.84, (half)i.around.x);
                half shade = saturate(d * 1.35 - 0.20 + (h - 0.5) * 0.35);
                shade = lerp(shade, (floor(shade * 4.0) + smoothstep(0.3, 0.7, frac(shade * 4.0))) * 0.25, 0.5);
                half3 col = lerp(_DarkColor.rgb, _LightColor.rgb, shade);
                half3 light = _PgWeatherLight.a > 0.0 ? _PgWeatherLight.rgb : half3(1, 1, 1);
                col *= lerp(half3(1, 1, 1), light, 0.6);
                col = lerp(col, unity_FogColor.rgb, saturate((half)(_Wall.y / 520.0)) * 0.55);
                return half4(col, top * ends * (half)_Wall.x);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
