Shader "PotionGiant/Pool"
{
    // The potion pool the giant stands in: thick violet-magenta liquid turning slowly around his robe, with glowing
    // veins, lazy bubbles and a bright frothy rim where it meets the pit wall and the cloth.
    // Everything between the "core" markers is plain HLSL that is also compiled by the offline preview.
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _DeepColor ("Deep", Color) = (0.20, 0.03, 0.36, 1)
        _MidColor ("Liquid", Color) = (0.62, 0.10, 0.72, 1)
        _HotColor ("Bright streaks", Color) = (1.0, 0.42, 0.86, 1)
        [HDR] _EmissionColor ("Vein glow", Color) = (2.6, 0.55, 2.4, 1)
        [HDR] _RimColor ("Rim glow", Color) = (2.2, 0.75, 1.9, 1)
        _OuterRadius ("Pit wall radius (m)", Float) = 20.9
        _InnerRadius ("Robe radius (m)", Float) = 9.8
        _RimWidth ("Rim width (m)", Range(0.2, 5)) = 1.7
        _SwirlSpeed ("Swirl speed", Range(0, 2)) = 1
        _Gloss ("Gloss", Range(0, 3)) = 1.2
        [NoScaleOffset] _SwirlTex ("Marble, veins, height, fine", 2D) = "gray" {}
        [NoScaleOffset] _BubbleTex ("Bubbles", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _DeepColor;
            float4 _MidColor;
            float4 _HotColor;
            float4 _EmissionColor;
            float4 _RimColor;
            float _OuterRadius;
            float _InnerRadius;
            float _RimWidth;
            float _SwirlSpeed;
            float _Gloss;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings vert(Attributes v)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ PG_LOW_DETAIL
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SwirlTex);  SAMPLER(sampler_SwirlTex);
            TEXTURE2D(_BubbleTex); SAMPLER(sampler_BubbleTex);
            #define TEX(name, uv) SAMPLE_TEXTURE2D(name, sampler##name, uv)
            float4 _PgSkyTop;       // set by SkyTint, w = 1 when set

            // <core>
            float2 Turn(float2 p, float a)
            {
                float s = sin(a);
                float c = cos(a);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            // Bubbles that swell slowly and pop, from one sample. Returns (rim, inside, normal xy).
            float4 PoolBubble(float2 uv, float t)
            {
                float4 b = TEX(_BubbleTex, uv);
                float life = frac(t * (0.10 + 0.10 * b.g) + b.g * 7.31);
                float grow = pow(max(life, 1e-4), 0.6) * smoothstep(1.0, 0.97, life);
                float d = b.r * 1.25;
                float r = 0.95 * grow;
                float inside = smoothstep(r, r - 0.08, d) * step(0.10, r);
                float rim = smoothstep(r - 0.34, r - 0.04, d) * inside;
                float pop = smoothstep(0.970, 0.980, life) * smoothstep(1.0, 0.985, life) * smoothstep(0.14, 0.04, abs(d - 0.98));
                float2 n = (b.ba * 2.0 - 1.0) * 1.25 / max(r, 0.15);
                return float4(max(rim, pop), inside, n * inside);
            }

            // p = metres from the middle of the pool
            float3 ShadePool(float2 p, float3 v, float3 sunDir, float3 sunCol, float3 ambient, float3 skyLow, float3 skyHigh, float t, float dist)
            {
                float r = max(length(p), 0.01);
                // Spiral arms that keep turning: two copies of the flow, each wound up for a while, cross-faded.
                float twist = 1.9 * log(r * 0.12 + 0.5);
                float speed = _SwirlSpeed * (0.10 + 0.75 / (1.0 + r * 0.14));
                float period = 16.0;
                float ph0 = frac(t / period);
                float ph1 = frac(t / period + 0.5);
                float w1 = abs(ph0 * 2.0 - 1.0);
                float spin = t * 0.020 * _SwirlSpeed;
                float2 q0 = Turn(p, twist + spin + speed * (ph0 - 0.5) * period * 0.30) / 15.0;
                float2 q1 = Turn(p, twist + spin + speed * (ph1 - 0.5) * period * 0.30) / 15.0 + 0.37;
                float4 s = lerp(TEX(_SwirlTex, q0), TEX(_SwirlTex, q1), w1);
                float fine = TEX(_SwirlTex, Turn(p, -twist * 0.5 - spin * 2.0) / 6.3 + 0.21).g;

                float4 bub = PoolBubble(Turn(p, spin * 1.6) / 9.0, t);
                #ifndef PG_LOW_DETAIL
                float4 bub2 = PoolBubble(Turn(p, spin * 1.2 + 1.3) / 4.1 + 0.5, t * 1.4);
                bub = lerp(bub2, bub, bub.y);
                // Height to normal with two extra taps along the texture axes.
                float e = 0.016;
                float hx = lerp(TEX(_SwirlTex, q0 + float2(e, 0.0)).b, TEX(_SwirlTex, q1 + float2(e, 0.0)).b, w1);
                float hy = lerp(TEX(_SwirlTex, q0 + float2(0.0, e)).b, TEX(_SwirlTex, q1 + float2(0.0, e)).b, w1);
                float2 slope = Turn(float2(s.b - hx, s.b - hy) * 2.6, -(twist + spin));
                #else
                float2 slope = float2(0.0, 0.0);
                #endif
                float3 n = normalize(float3(slope.x + bub.z * 0.7, 1.0, slope.y + bub.w * 0.7));

                // Rim: distance to the pit wall or to the robe, wobbling like froth.
                float wob = (s.r - 0.5) * 1.3 + 0.18 * sin(atan2(p.y, p.x) * 9.0 + t * 0.7);
                float edge = min(_OuterRadius - r, r - _InnerRadius) + wob * _RimWidth * 0.35;
                float rim = 1.0 - smoothstep(0.0, _RimWidth, edge);
                float rimLine = 1.0 - smoothstep(0.0, _RimWidth * 0.28, edge);

                float3 col = lerp(_DeepColor.rgb, _MidColor.rgb, smoothstep(0.20, 0.72, s.r));
                col = lerp(col, _HotColor.rgb, smoothstep(0.66, 0.98, s.r) * 0.65 + rim * 0.35);
                float3 h = normalize(v + sunDir);
                float nh = saturate(dot(n, h));
                float nv = saturate(abs(dot(n, v)));
                float3 light = ambient * 0.8 + sunCol * (0.15 + 0.50 * saturate(dot(n, sunDir)));
                col *= light * _BaseColor.rgb;

                // Glow from inside: veins, streaks, bubbles and the rim.
                float pulse = 0.85 + 0.15 * sin(t * 0.8 + r * 0.35);
                float vein = saturate(s.g * 1.1 + fine * 0.40 * smoothstep(0.35, 0.75, s.r));
                float3 glow = _EmissionColor.rgb * (vein * vein * 0.75 + 0.10 * s.r + 0.05) * pulse;
                glow += _RimColor.rgb * (rim * rim * 0.38 + rimLine * (0.50 + 0.35 * s.g));
                glow += _RimColor.rgb * (bub.x * 0.50 + bub.y * 0.10);
                col = col * (1.0 - 0.35 * bub.y) + glow;

                // Wet, syrupy highlights.
                float fresnel = 0.03 + 0.97 * pow(1.0 - nv, 5.0);
                float3 rdir = reflect(-v, n);
                col = lerp(col, lerp(skyLow, skyHigh, saturate(rdir.y * 1.3)) * float3(1.0, 0.80, 1.05), fresnel * 0.55);
                col += sunCol * (pow(nh, 160.0) * 1.8 + pow(nh, 24.0) * 0.14) * _Gloss;
                return col;
            }
            // </core>

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 centre = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                #ifdef PG_LOW_DETAIL
                Light l = GetMainLight();
                #else
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                #endif
                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = max(length(toCam), 1e-3);
                float3 skyHigh = _PgSkyTop.w > 0.5 ? _PgSkyTop.rgb : unity_FogColor.rgb * float3(0.23, 0.47, 1.05);
                float3 c = ShadePool(i.positionWS.xz - centre.xz, toCam / dist, l.direction, l.color * l.shadowAttenuation,
                    SampleSH(float3(0.0, 1.0, 0.0)), unity_FogColor.rgb, skyHigh, _Time.y, dist);
                float eye = -TransformWorldToView(i.positionWS).z;
                c = MixFog(c, ComputeFogFactorZ0ToFar(max(eye - _ProjectionParams.y, 0.0)));
                return half4(c, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragNone
            #pragma multi_compile_instancing
            half4 fragNone(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            half4 fragDepth(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragNormal
            #pragma multi_compile_instancing
            half4 fragNormal(Varyings i) : SV_Target { return half4(0.0, 1.0, 0.0, 0.0); }
            ENDHLSL
        }
    }
    Fallback Off
}
