// Every weather particle: rain drops, splashes, ripples, flakes, hail, fog and dust banks, blowing sand, leaves.
// Unlit, but tinted by _PgWeatherLight so rain and snow are dark in a storm and light up with the lightning.
// One texture, no keywords, so there is a single cheap variant on every device.
// Globals read: _PgWeatherLight (set by WeatherSystem).
Shader "PotionGiant/WeatherParticle"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Lit ("Follows the weather light", Range(0, 1)) = 0.8
        _FogMix ("Fades into the fog", Range(0, 1)) = 0.5
        _FadeNear ("Invisible closer than (m)", Float) = 0.3
        _FadeFar ("Fully visible from (m)", Float) = 1.2
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend (10 = alpha, 1 = additive)", Float) = 10
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeatherParticle"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha [_DstBlend], One [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Lit;
                half _FogMix;
                float _FadeNear;
                float _FadeFar;
                float _DstBlend;
            CBUFFER_END

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            half4 _PgWeatherLight;      // rgb = brightness of things floating in the air; 0 before the weather runs

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);

                half3 light = _PgWeatherLight.a > 0.0 ? _PgWeatherLight.rgb : half3(1, 1, 1);
                half4 c = v.color * _BaseColor;
                c.rgb *= lerp(half3(1, 1, 1), light, _Lit);

                // The scene uses linear fog: the same 0..1 as everything else, worked out per vertex.
                float viewDepth = -TransformWorldToView(p).z;
                half clear = saturate(viewDepth * unity_FogParams.z + unity_FogParams.w);
                c.rgb = lerp(c.rgb, unity_FogColor.rgb, (1.0 - clear) * _FogMix * step(0.0001, abs(unity_FogParams.z)));

                c.a *= saturate((viewDepth - _FadeNear) / max(_FadeFar - _FadeNear, 0.01));
                o.color = c;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                return t * i.color;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
