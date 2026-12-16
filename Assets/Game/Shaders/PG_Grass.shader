// Grass, flowers, ferns, reeds, pebbles and mushrooms baked into chunk meshes by DetailPart. One material, one atlas.
//
// Compact vertex (20 bytes). Object space is the chunk box scaled to -1..1; the chunk's uniform scale brings it back.
//   POSITION  snorm16 x4   xyz = position, w = height above the ground / 4 m
//   NORMAL    snorm8  x4   xyz = soft ground normal (world space, chunks are never rotated), w = 0 at the root .. 1 at the tip
//   COLOR     unorm8  x4   rgb = tip tint (gamma, multiplies 2 x the atlas colour), a = thinning order of the plant 0..1
//   TEXCOORD0 unorm16 x2   atlas uv
//
// Globals: _PgGrass (x = density 0..1, y = fade start m, z = 1 / fade length, w = max distance; w = 0 means show everything),
// _PgPlayer (xyz = feet, w = push radius), both set by GrassField; _PgWind, _PgSnow, PG_LOW_DETAIL.
Shader "PG/Grass"
{
    Properties
    {
        [MainTexture] _BaseMap ("Detail atlas (RGB, A cut-out)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha cut-off", Range(0.05, 0.95)) = 0.38
        _WindStrength ("Wind strength", Range(0, 3)) = 1
        _Translucency ("Back-lit translucency", Range(0, 2)) = 0.7
        _RootShade ("Root darkening", Range(0, 1)) = 0.35
        _GroundBlend ("Melt into the ground colour", Range(0, 1)) = 1
        [NoScaleOffset] _GroundMap ("Terrain colour seen from above", 2D) = "gray" {}
        _GroundRect ("Map origin x, z and 1 / size", Vector) = (-170, -170, 0.00294118, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }
        LOD 100
        Cull Off

        HLSLINCLUDE
        #define _ALPHATEST_ON 1      // gives us AlphaClip(), which also feeds alpha-to-coverage when MSAA is on
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _GroundRect;
            half4 _BaseColor;
            half _Cutoff;
            half _WindStrength;
            half _Translucency;
            half _RootShade;
            half _GroundBlend;
        CBUFFER_END

        TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
        TEXTURE2D(_GroundMap);  SAMPLER(sampler_GroundMap);

        float4 _PgWind;
        float _PgSnow;
        float4 _PgPlayer;
        float4 _PgGrass;

        struct Attributes
        {
            float4 positionOS : POSITION;
            half4 normalTip : NORMAL;
            half4 tint : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        half3 GammaToLin(half3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

        // How much of a plant is left: 1 = full size, 0 = gone. Plants leave one after the other in the order of their
        // thinning value, so the field thins out evenly. Must match GrassField.KeepAt.
        float PlantSize(float3 positionWS, float order)
        {
            if (_PgGrass.w <= 0.0) return 1.0;
            float dist = distance(positionWS, _WorldSpaceCameraPos);
            float keep = _PgGrass.x * (1.0 - 0.62 * saturate((dist / _PgGrass.w - 0.2) / 0.7));
            return saturate((keep - order) * 12.0 + 0.5 * step(0.999, keep)) * saturate(1.0 - (dist - _PgGrass.y) * _PgGrass.z);
        }

        // World position after shrinking, wind and the player walking through. gustLight = brightness of the passing gust.
        float3 GrassPosition(Attributes v, out float size, out half gustLight)
        {
            float3 p = TransformObjectToWorld(v.positionOS.xyz);
            float height = v.positionOS.w * 4.0;
            float tip = v.normalTip.w;
            size = PlantSize(p, v.tint.a);
            p.y -= height * (1.0 - size) + (1.0 - size) * 0.04;
            height *= size;

            float windSpeed = length(_PgWind.xz);
            float2 dir = windSpeed > 0.05 ? _PgWind.xz / max(windSpeed, 0.0001) : float2(0.87, 0.49);
            float strength = saturate((windSpeed > 0.05 ? windSpeed : 1.8) / 14.0);
            float t = _Time.y;
            float along = dot(p.xz, dir);
            float phase = v.tint.a * 43.0;

            // Gusts are broad waves travelling across the field; every plant adds its own small nervous sway.
            float wave = sin(along * 0.24 - t * (1.3 + 3.0 * strength) + sin(dot(p.xz, float2(-dir.y, dir.x)) * 0.17 + 1.3) * 1.4);
        #if defined(PG_LOW_DETAIL)
            float sway = wave * 0.6 + 0.3;
            float side = 0.0;
            gustLight = 0;
        #else
            wave += 0.45 * sin(along * 0.61 - t * (2.3 + 4.0 * strength) + p.z * 0.21);
            float sway = wave * 0.55 + 0.35 + 0.35 * sin(t * lerp(2.2, 8.0, strength) + phase);
            float side = 0.3 * sin(t * lerp(1.7, 6.0, strength) + phase * 1.7);
            gustLight = (half)(saturate(wave * 0.6) * tip * (0.35 + 0.65 * strength));
        #endif
            float lean = height * tip * (0.10 + 0.62 * strength + 0.25 * saturate(_PgWind.w)) * _WindStrength;
            float2 offset = (dir * (sway + 0.5 * strength) + float2(-dir.y, dir.x) * side) * lean;

            // Grass parts around the player's legs.
            float2 away = p.xz - _PgPlayer.xz;
            float d = length(away);
            float push = saturate(1.0 - d / max(_PgPlayer.w, 0.001)) * step(0.001, _PgPlayer.w) * saturate(1.6 - abs(p.y - _PgPlayer.y));
            push *= push * (3.0 - 2.0 * push);
            offset = lerp(offset, away / max(d, 0.05) * height * tip * 0.75, push);

            p.xz += offset;
            p.y -= min(dot(offset, offset) / max(height * 1.8, 0.05), height * 0.6) + push * height * tip * 0.35;
            return p;
        }

        half GrassAlpha(half alpha, float2 uv)
        {
            float2 px = uv * _BaseMap_TexelSize.zw;
            float2 dx = ddx(px), dy = ddy(px);
            float mip = max(0.0, 0.5 * log2(max(max(dot(dx, dx), dot(dy, dy)), 1e-6)));
            return alpha * (half)(1.0 + min(mip, 6.0) * 0.1);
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 positionWS : TEXCOORD1;      // w = fog factor
                half4 tip : TEXCOORD2;              // rgb = tint of the upper part (linear, x2 applied), a = 0 root .. 1 tip
                half4 root : TEXCOORD3;             // rgb = ground colour (linear), a = light of a passing gust
            #if defined(PG_LOW_DETAIL)
                half3 light : TEXCOORD4;            // all lighting, worked out per vertex
            #else
                half3 normalWS : TEXCOORD4;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Light passing through the blades when looking toward the sun.
            half Through(half3 viewWS, half3 sunDir)
            {
                half t = saturate(dot(viewWS, -sunDir));
                return t * t * t;
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float size; half gustLight;
                float3 positionWS = GrassPosition(v, size, gustLight);
                if (size < 0.02)
                {
                    o.positionCS = float4(2.0, 2.0, 2.0, 1.0);      // the whole plant collapses into one point off screen
                    return o;
                }
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionWS = float4(positionWS, ComputeFogFactor(o.positionCS.z));
                o.uv = v.uv;
                o.tip = half4(GammaToLin(v.tint.rgb) * _BaseColor.rgb * 2.0, v.normalTip.w);
                o.root = half4(SAMPLE_TEXTURE2D_LOD(_GroundMap, sampler_GroundMap, (positionWS.xz - _GroundRect.xy) * _GroundRect.z, 0).rgb, gustLight);

                half3 N = normalize(v.normalTip.xyz);
            #if defined(PG_LOW_DETAIL)
                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                Light sun = GetMainLight();
                #else
                Light sun = GetMainLight(shadowCoord);
                #endif
                half3 viewWS = GetWorldSpaceNormalizeViewDir(positionWS);
                half wrapped = saturate(dot(N, sun.direction) * 0.8 + 0.2);
                half shadow = sun.shadowAttenuation * sun.distanceAttenuation;
                o.light = sun.color * (shadow * (wrapped + Through(viewWS, sun.direction) * v.normalTip.w * _Translucency)) + SampleSH(N);
            #else
                o.normalWS = N;
            #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half alpha = AlphaClip(GrassAlpha(tex.a, i.uv), _Cutoff);

                half tip = saturate(i.tip.a);
                half3 upper = tex.rgb * i.tip.rgb;
                // The foot of every plant takes the ground colour (keeping the painted strokes), so the field has no hard edge.
                half stroke = dot(upper, half3(0.3, 0.59, 0.11)) / max(dot(i.root.rgb, half3(0.3, 0.59, 0.11)), 0.02);
                half3 lower = i.root.rgb * clamp(stroke, 0.6, 1.3);
                half melt = smoothstep(0.0, 0.62, tip);
                half3 albedo = lerp(upper, lerp(lower, upper, melt), _GroundBlend);

                half snow = saturate((half)_PgSnow) * smoothstep(0.15, 0.75, tip + (tex.g - 0.4) * 0.5);
                albedo = lerp(albedo, half3(0.86, 0.91, 0.98), snow * 0.9);

                half rootShade = lerp(1.0 - _RootShade, 1.0, smoothstep(0.0, 0.55, tip));
            #if defined(PG_LOW_DETAIL)
                half3 color = albedo * i.light * rootShade;
            #else
                float3 positionWS = i.positionWS.xyz;
                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                shadowCoord = ComputeScreenPos(TransformWorldToHClip(positionWS));
                #endif
                Light sun = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
                half shadow = sun.shadowAttenuation * sun.distanceAttenuation;
                half3 viewWS = GetWorldSpaceNormalizeViewDir(positionWS);
                half3 N = normalize(i.normalWS);

                half wrapped = saturate(dot(N, sun.direction) * 0.8 + 0.2);
                half3 color = albedo * (sun.color * (wrapped * shadow * rootShade) + SampleSH(N) * rootShade);
                color += albedo * sun.color * half3(1.3, 1.2, 0.55) * (Through(viewWS, sun.direction) * _Translucency * tip * shadow * (1.0 - snow));
                // The passing gust bends the tips and they catch the sky for a moment.
                color += (albedo * 0.35 + 0.02) * sun.color * (i.root.a * lerp(0.3, 1.0, shadow));

                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light l = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                    color += albedo * l.color * (l.distanceAttenuation * saturate(dot(N, l.direction) * 0.6 + 0.4) * rootShade);
                LIGHT_LOOP_END
                #endif
            #endif

                color = MixFog(color, i.positionWS.w);
                return half4(color, alpha);
            }
            ENDHLSL
        }

        // No ShadowCaster on purpose: grass receives shadows but casts none.
        // The two depth passes exist for effects that need them; DetailPart switches them off on the shared material because
        // drawing the whole field twice is not worth what soft particles and ambient occlusion gain from it.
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
                float size; half gustLight;
                float3 positionWS = GrassPosition(v, size, gustLight);
                o.positionCS = size < 0.02 ? float4(2.0, 2.0, 2.0, 1.0) : TransformWorldToHClip(positionWS);
                o.uv = v.uv;
                return o;
            }

            half Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(GrassAlpha(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.uv) - _Cutoff);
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
                float size; half gustLight;
                float3 positionWS = GrassPosition(v, size, gustLight);
                o.positionCS = size < 0.02 ? float4(2.0, 2.0, 2.0, 1.0) : TransformWorldToHClip(positionWS);
                o.uv = v.uv;
                o.normalWS = v.normalTip.xyz;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(GrassAlpha(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.uv) - _Cutoff);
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
