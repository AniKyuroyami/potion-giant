// Leaf cards for trees, pines, bushes and ferns: alpha-clipped, two-sided, soft painted light.
// The mesh normals are expected to be transferred from a sphere around the crown, so a card lights as part of one big
// round volume. They are therefore never flipped on back faces.
// Globals read: _PgWind (xyz = direction * m/s, w = gust 0..1, zero = light breeze), _PgSnow (0..1), PG_LOW_DETAIL.
Shader "PG/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap ("Leaf card (RGB colour, A cut-out)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha cut-off", Range(0.05, 0.95)) = 0.4
        _WindStrength ("Wind strength", Range(0, 3)) = 1
        _Translucency ("Back-lit translucency", Range(0, 2)) = 0.8
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 0)
        [Normal] _BumpMap ("Normal map (optional)", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0, 2)) = 1
        _CrownShade ("Dark inside and below the crown", Range(0, 1)) = 0.65
        _ColorVariation ("Colour variation per plant", Range(0, 1)) = 0.5
        _Flutter ("Leaf flutter", Range(0, 2)) = 1

        [HideInInspector] _MainTex ("", 2D) = "white" {}
        [HideInInspector] _Color ("", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"      // wind needs each plant's own origin
        }
        LOD 200
        Cull Off

        HLSLINCLUDE
        #define _ALPHATEST_ON 1      // gives us AlphaClip(), which also feeds alpha-to-coverage when MSAA is on
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _Color;
            half _Cutoff;
            half _WindStrength;
            half _Translucency;
            half _BumpScale;
            half _CrownShade;
            half _ColorVariation;
            half _Flutter;
        CBUFFER_END

        TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);    SAMPLER(sampler_BumpMap);

        // Set once for the whole scene, so they live outside the material buffer.
        float4 _PgWind;
        float _PgSnow;

        float3 PlantOrigin() { return float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23); }

        // Direction (xz) and strength 0..1 of the wind. Strength 1 is a storm of about 14 m/s.
        void ReadWind(out float2 dir, out float strength, out float gust)
        {
            float speed = length(_PgWind.xz);
            dir = speed > 0.05 ? _PgWind.xz / max(speed, 0.0001) : float2(0.87, 0.49);
            strength = saturate((speed > 0.05 ? speed : 1.8) / 14.0);
            gust = saturate(_PgWind.w);
        }

        // Slow sway of the whole plant, growing with the height above its root, plus a small flutter at the card edges.
        float3 ApplyWind(float3 positionWS, float2 uv)
        {
            float3 origin = PlantOrigin();
            float2 dir; float strength, gust;
            ReadWind(dir, strength, gust);

            float t = _Time.y;
            float phase = dot(origin.xz, float2(0.131, 0.173));
            float h = max(positionWS.y - origin.y, 0.0);
            float bend = h * h / (h + 5.0) * 0.1;                  // about 0.07 at 2 m, 0.67 at 10 m
            float amplitude = lerp(0.09, 0.95, strength) * (1.0 + 0.7 * gust);
            float sway = sin(t * (0.9 + strength) + phase) * 0.55
                       + sin(t * (2.1 + 1.6 * strength) + phase * 2.3 + h * 0.25) * 0.25
                       + 1.1 * strength;                            // leans away from a strong wind
            float cross_ = sin(t * 1.3 + phase * 1.9 + h * 0.2) * 0.22;
            float3 offset = float3(dir.x * sway - dir.y * cross_, 0.0, dir.y * sway + dir.x * cross_) * (amplitude * bend);

        #if !defined(PG_LOW_DETAIL)
            float2 fromCentre = abs(uv - 0.5) * 2.0;
            float edge = saturate(max(fromCentre.x, fromCentre.y));
            float leafPhase = dot(positionWS, float3(2.7, 1.9, 3.3));
            float speed = lerp(3.2, 11.0, strength);
            float2 shake = float2(sin(t * speed + leafPhase), sin(t * speed * 1.31 + leafPhase * 1.7));
            float flutter = edge * (0.018 + 0.07 * strength + 0.03 * gust) * _Flutter;
            offset += float3(dir.x * shake.x, shake.y * 0.8, dir.y * shake.x) * flutter;
        #endif
            return positionWS + offset * _WindStrength;
        }

        // Alpha of small mips fades out, which makes far crowns go bald. Push it back up with the mip level.
        half LeafAlpha(half alpha, float2 uv)
        {
            float2 px = uv * _BaseMap_TexelSize.zw;
            float2 dx = ddx(px), dy = ddy(px);
            float mip = max(0.0, 0.5 * log2(max(max(dot(dx, dx), dot(dy, dy)), 1e-6)));
            return alpha * (half)(1.0 + min(mip, 6.0) * 0.22);
        }

        float Hash12(float2 p)
        {
            float3 p3 = frac(p.xyx * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            AlphaToMask On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ PG_LOW_DETAIL
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 positionWS : TEXCOORD1;      // w = fog factor
                half4 normalWS : TEXCOORD2;         // w = crown shade (1 = outside, 0 = deep inside)
                half4 tint : TEXCOORD3;             // rgb = per plant colour shift
            #if !defined(PG_LOW_DETAIL)
                half4 tangentWS : TEXCOORD4;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);

                // Inside of the crown: distance from the middle of the renderer bounds, 0 at the middle, 1 at the surface.
                // The bounds are zero when instancing is used; then only the normal decides.
                float3 extent = (unity_RendererBounds_Max.xyz - unity_RendererBounds_Min.xyz) * 0.5;
                float outside = 1.0;
                if (extent.y > 0.01)
                {
                    float3 rel = (positionWS - (unity_RendererBounds_Max.xyz + unity_RendererBounds_Min.xyz) * 0.5) / max(extent, 0.05);
                    rel.y = max(rel.y, rel.y * 0.35);              // the lower half counts as inside: the trunk is down there
                    outside = smoothstep(0.15, 0.85, length(rel));
                }
                float under = smoothstep(-0.85, 0.45, normalWS.y);
                o.normalWS = half4(normalWS, (half)(outside * 0.55 + under * 0.45));

                // Every plant gets its own slightly warmer, cooler, lighter or darker green.
                float3 origin = PlantOrigin();
                float a = Hash12(floor(origin.xz * 2.0) + 11.0), b = Hash12(floor(origin.xz * 2.0) + 47.0);
                float3 shift = lerp(float3(0.82, 0.94, 1.05), float3(1.22, 1.08, 0.80), a) * lerp(0.84, 1.14, b);
                o.tint = half4(lerp(1.0, shift, _ColorVariation), 0);

                positionWS = ApplyWind(positionWS, v.uv);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionWS = float4(positionWS, ComputeFogFactor(o.positionCS.z));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
            #if !defined(PG_LOW_DETAIL)
                o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz, false), v.tangentOS.w * GetOddNegativeScale());
            #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half alpha = AlphaClip(LeafAlpha(tex.a, i.uv), _Cutoff);

                float3 positionWS = i.positionWS.xyz;
                half3 viewWS = GetWorldSpaceNormalizeViewDir(positionWS);
                half3 crownN = normalize(i.normalWS.xyz + half3(0, 0.001, 0));
                half3 N = crownN;
            #if !defined(PG_LOW_DETAIL)
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half3 bitangent = cross(crownN, i.tangentWS.xyz) * i.tangentWS.w;
                N = normalize(crownN + i.tangentWS.xyz * nTS.x + bitangent * nTS.y);
            #endif

                half3 albedo = tex.rgb * _BaseColor.rgb * i.tint.rgb;
                half crown = saturate(i.normalWS.w);

            #if !defined(PG_LOW_DETAIL)
                // Soft patches of lighter new growth, so a crown is never one flat green.
                half patch_ = (half)(sin(positionWS.x * 1.1 + positionWS.y * 0.7) * sin(positionWS.z * 0.9 - positionWS.y * 1.3 + 1.7));
                albedo *= 1.0 + half3(0.16, 0.10, -0.06) * patch_ * _ColorVariation;
            #endif

                half snow = saturate((half)_PgSnow) * smoothstep(0.05, 0.6, crownN.y + (tex.g - 0.4) * 0.6);
                albedo = lerp(albedo, half3(0.86, 0.91, 0.98), snow * 0.92);

                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
                shadowCoord = ComputeScreenPos(TransformWorldToHClip(positionWS));
            #endif
                Light sun = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
                half shadow = sun.shadowAttenuation * sun.distanceAttenuation;

                half shade = lerp(1.0, lerp(0.34, 1.06, crown), _CrownShade);      // painted dark heart of the crown
                half occlusion = shade;
            #if defined(_SCREEN_SPACE_OCCLUSION) && !defined(PG_LOW_DETAIL)
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                occlusion *= lerp(1.0, SampleAmbientOcclusion(screenUV), 0.5);
            #endif

                // Wrapped sun: leaves scatter light, so the terminator is soft and the shade side is never dead.
                half ndl = dot(N, sun.direction);
                half wrapped = saturate((ndl + 0.45) / 1.45);
                wrapped *= wrapped * 0.35 + 0.65;
                half3 direct = sun.color * (wrapped * shadow * lerp(0.7, 1.0, shade));

                // Looking toward the sun through the leaves: warm yellow-green glow, strongest at the crown edge.
                half through = pow(saturate(dot(viewWS, -normalize(sun.direction + crownN * 0.35))), 3.0) * 0.9 + saturate(-ndl) * 0.18;
                half3 glow = sun.color * albedo * half3(1.35, 1.25, 0.55) * (through * _Translucency * lerp(0.2, 1.0, shadow) * lerp(0.35, 1.0, crown) * (1.0 - snow * 0.8));

                half3 ambient = SampleSH(N) * occlusion;
                half3 color = albedo * (direct + ambient) + glow;

            #if !defined(PG_LOW_DETAIL)
                // Sky sheen on leaves seen edge-on, and a small waxy highlight.
                half fresnel = pow(1.0 - saturate(dot(crownN, viewWS)), 4.0);
                color += SampleSH(crownN) * albedo * (fresnel * 0.5 * occlusion);
                half3 halfDir = SafeNormalize(sun.direction + viewWS);
                color += sun.color * (pow(saturate(dot(N, halfDir)), 22.0) * 0.07 * shadow * tex.g * shade);

                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light l = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                    color += albedo * l.color * (l.distanceAttenuation * saturate((dot(N, l.direction) + 0.5) / 1.5) * shade);
                LIGHT_LOOP_END
                #endif
            #endif

                color += _EmissionColor.rgb * lerp(0.35, 1.0, saturate(tex.g * 1.6));
                color = MixFog(color, i.positionWS.w);
                return half4(color, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ PG_LOW_DETAIL
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 positionWS = ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDir = normalize(_LightPosition - positionWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                // The card normals belong to the crown, not to the card, so bias along the light only.
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, lightDir, lightDir)));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(LeafAlpha(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.uv) - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ PG_LOW_DETAIL
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(LeafAlpha(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.uv) - _Cutoff);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ PG_LOW_DETAIL
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normalWS = (half3)TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(LeafAlpha(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.uv) - _Cutoff);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = saturate(PackNormalOctQuadEncode(normalize(i.normalWS)) * 0.5 + 0.5);
                return half4(PackFloat2To888(oct), 0);
            #else
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
