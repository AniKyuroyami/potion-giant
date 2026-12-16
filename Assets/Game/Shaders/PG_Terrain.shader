// The whole island ground in one material.
// Nine painted ground layers (texture arrays built by GroundLayersImporter) are mixed by two splat maps read from
// world XZ, with height-based blending so stones poke through sand and grass. Steep slopes turn to rock by themselves,
// rock is projected from three sides, a rotated second copy and a far copy hide the tiling, ground near the water line
// is wet, and _PgSnow whitens it. PG_LOW_DETAIL is the phone path: two strongest layers, no normals, 5 to 7 samples.
Shader "PG/Terrain"
{
    Properties
    {
        [NoScaleOffset] _GroundColour ("Ground colour (rgb) + height (a)", 2DArray) = "" {}
        [NoScaleOffset] _GroundDetail ("Ground normal xy, AO, smoothness", 2DArray) = "" {}
        [NoScaleOffset] _SplatA ("Splat A: grass, forest, dirt, mud", 2D) = "black" {}
        [NoScaleOffset] _SplatB ("Splat B: cliff rock, heath, sand, cobble", 2D) = "black" {}

        [Header(Layout in metres)]
        _MapRect ("Splat rect: min x, min z, 1/size x, 1/size z", Vector) = (-170, -170, 0.00294117647, 0.00294117647)
        _WorldOffset ("World offset (previews away from the origin)", Vector) = (0, 0, 0, 0)
        _TilesA ("Tile size: grass, forest, dirt, mud", Vector) = (4, 4, 4, 4)
        _TilesB ("Tile size: cliff rock, heath, sand, cobble", Vector) = (8, 4, 4, 3)
        _PitTile ("Tile size: pit rock", Float) = 6
        _PitRadius ("Pit radius", Float) = 22.5

        [Header(Layer tints)]
        _Tint0 ("Village grass", Color) = (1, 1, 1, 1)
        _Tint1 ("Forest floor", Color) = (1, 1, 1, 1)
        _Tint2 ("Ruins dirt", Color) = (1, 1, 1, 1)
        _Tint3 ("Swamp mud", Color) = (1, 1, 1, 1)
        _Tint4 ("Cliff rock", Color) = (1, 1, 1, 1)
        _Tint5 ("Cliff top heath", Color) = (1, 1, 1, 1)
        _Tint6 ("Sand", Color) = (1, 1, 1, 1)
        _Tint7 ("Cobble road", Color) = (1, 1, 1, 1)
        _Tint8 ("Pit rock", Color) = (1, 1, 1, 1)

        [Header(Surface)]
        _HeightBlend ("Height blend sharpness", Range(0, 16)) = 8
        _NormalStrength ("Normal strength", Range(0, 2)) = 1
        _OcclusionStrength ("AO strength", Range(0, 1)) = 1
        _SmoothnessScale ("Smoothness scale", Range(0, 1.5)) = 0.8
        _SlopeStart ("Rock starts (normal y)", Range(0, 1)) = 0.80
        _SlopeEnd ("Full rock (normal y)", Range(0, 1)) = 0.64
        _MacroStrength ("Large-scale colour variation", Range(0, 1)) = 0.8
        _FarScale ("Far copy scale", Float) = 4.7
        _FarRange ("Far copy fade start, end (m)", Vector) = (14, 70, 0, 0)

        [Header(Water edge)]
        _WaterLine ("Wet below this height (m)", Float) = 0.8
        _WetDarken ("Wet darkening", Range(0, 1)) = 0.5

        [Header(Runtime tint)]
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "PG_Common.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MapRect;
            float4 _WorldOffset;
            float4 _TilesA;
            float4 _TilesB;
            float4 _FarRange;
            half4 _Tint0;
            half4 _Tint1;
            half4 _Tint2;
            half4 _Tint3;
            half4 _Tint4;
            half4 _Tint5;
            half4 _Tint6;
            half4 _Tint7;
            half4 _Tint8;
            half4 _BaseColor;
            half4 _EmissionColor;
            float _PitTile;
            float _PitRadius;
            float _WaterLine;
            float _FarScale;
            half _HeightBlend;
            half _NormalStrength;
            half _OcclusionStrength;
            half _SmoothnessScale;
            half _SlopeStart;
            half _SlopeEnd;
            half _MacroStrength;
            half _WetDarken;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ PG_LOW_DETAIL

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D_ARRAY(_GroundColour); SAMPLER(sampler_GroundColour);
            TEXTURE2D_ARRAY(_GroundDetail);
            TEXTURE2D(_SplatA); SAMPLER(sampler_SplatA);
            TEXTURE2D(_SplatB);

            #define LAYERS 9
            #define CLIFF 4
            #define PIT 8

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4 fogAndLight : TEXCOORD2;   // x fog, yzw vertex lights
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if !defined(_FOG_FRAGMENT)
                    o.fogAndLight.x = ComputeFogFactor(o.positionCS.z);
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    o.fogAndLight.yzw = VertexLighting(o.positionWS, o.normalWS);
                #endif
                return o;
            }

            float LayerTile(int i)
            {
                return i < 4 ? _TilesA[i] : i < 8 ? _TilesB[i - 4] : _PitTile;
            }

            half3 LayerTint(int i)
            {
                half3 t[LAYERS] = { _Tint0.rgb, _Tint1.rgb, _Tint2.rgb, _Tint3.rgb, _Tint4.rgb, _Tint5.rgb, _Tint6.rgb, _Tint7.rgb, _Tint8.rgb };
                return t[i];
            }

            // World position with its screen derivatives: every sample sits inside a branch, so gradients are explicit.
            struct Surf { float3 p, dx, dy; half3 n; half pick, far; };

            half4 Colour(float2 uv, int layer, float2 dx, float2 dy) { return SAMPLE_TEXTURE2D_ARRAY_GRAD(_GroundColour, sampler_GroundColour, uv, layer, dx, dy); }
            half4 Detail(float2 uv, int layer, float2 dx, float2 dy) { return SAMPLE_TEXTURE2D_ARRAY_GRAD(_GroundDetail, sampler_GroundColour, uv, layer, dx, dy); }

            static const float2x2 Turn1 = float2x2(0.7986, 0.6018, -0.6018, 0.7986);    // 37 degrees
            static const float2x2 Turn2 = float2x2(0.3420, -0.9397, 0.9397, 0.3420);    // -70 degrees

            // Layer weights at a point: splats, the pit, and rock wherever the ground is too steep to hold soil.
            void Weights(float3 p, half3 n, half wobble, out float w[LAYERS])
            {
                float2 uv = saturate((p.xz - _MapRect.xy) * _MapRect.zw);
                half4 a = SAMPLE_TEXTURE2D(_SplatA, sampler_SplatA, uv);
                half4 b = SAMPLE_TEXTURE2D(_SplatB, sampler_SplatA, uv);
                float r = length(p.xz) + (wobble - 0.5) * 0.9;
                half steep = 1.0h - smoothstep(_SlopeEnd, _SlopeStart, n.y + (wobble - 0.5h) * 0.10h);
                half pit = 1.0 - smoothstep(_PitRadius - 0.25, _PitRadius + 0.25, r);
                half pitWall = 1.0 - smoothstep(_PitRadius + 2.0, _PitRadius + 4.0, r);
                half keep = (1.0h - pit) * (1.0h - steep);
                w[0] = a.r * keep; w[1] = a.g * keep; w[2] = a.b * keep; w[3] = a.a * keep;
                w[4] = b.r * keep; w[5] = b.g * keep; w[6] = b.b * keep; w[7] = b.a * keep;
                w[0] += saturate(1.0h - dot(a, 1.0h) - dot(b, 1.0h)) * keep;      // unpainted ground is grass
                w[4] += steep * (1.0h - pit) * (1.0h - pitWall);
                w[8] = pit + steep * (1.0h - pit) * pitWall;
            }

            #if !defined(PG_LOW_DETAIL)

            // Flat ground, seen from above: the painted tile, broken up by a turned, larger copy of itself.
            void Planar(Surf s, int layer, out half4 col, out half4 det, out half3 nrm)
            {
                float inv = 1.0 / LayerTile(layer);
                col = Colour(s.p.xz * inv, layer, s.dx.xz * inv, s.dy.xz * inv);
                det = Detail(s.p.xz * inv, layer, s.dx.xz * inv, s.dy.xz * inv);
                half3 t = PgUnpackXY(det.rg, _NormalStrength);

                float inv2 = inv / 1.73;
                float2 uv2 = mul(Turn1, s.p.xz) * inv2 + 0.37, dx2 = mul(Turn1, s.dx.xz) * inv2, dy2 = mul(Turn1, s.dy.xz) * inv2;
                half4 col2 = Colour(uv2, layer, dx2, dy2);
                half4 det2 = Detail(uv2, layer, dx2, dy2);
                half3 t2 = PgUnpackXY(det2.rg, _NormalStrength);
                t2.xy = mul(t2.xy, (half2x2)Turn1);
                half m = saturate(((s.pick * 2.0h - 1.0h) * 1.3h + (col2.a - col.a)) * 2.5h + 0.5h);
                col = lerp(col, col2, m);
                det = lerp(det, det2, m);
                t = lerp(t, t2, m);

                UNITY_BRANCH if (s.far > 0.01h)
                {
                    float inv3 = inv / _FarScale;
                    half4 col3 = Colour(mul(Turn2, s.p.xz) * inv3, layer, mul(Turn2, s.dx.xz) * inv3, mul(Turn2, s.dy.xz) * inv3);
                    col.rgb = lerp(col.rgb, col3.rgb, s.far * 0.6h);
                }
                nrm = normalize(half3(s.n.x + t.x, s.n.y * t.z, s.n.z + t.y));
            }

            // Rock: projected along the three world axes so cliffs do not smear. V is always up, so strata stay level.
            void Triplanar(Surf s, int layer, out half4 col, out half4 det, out half3 nrm)
            {
                half3 b = abs(s.n);
                b = b * b; b = b * b;
                b = max(b / (b.x + b.y + b.z) - 0.1h, 0.0h);
                float inv = 1.0 / LayerTile(layer), inv2 = inv / 3.1;
                half total = 0.0h;
                col = 0; det = 0; nrm = 0;
                UNITY_LOOP for (int axis = 0; axis < 3; axis++)
                {
                    half w = b[axis];
                    UNITY_BRANCH if (w > 0.0h)
                    {
                        float2 uv = axis == 0 ? s.p.zy : axis == 1 ? s.p.xz : s.p.xy;
                        float2 dx = axis == 0 ? s.dx.zy : axis == 1 ? s.dx.xz : s.dx.xy;
                        float2 dy = axis == 0 ? s.dy.zy : axis == 1 ? s.dy.xz : s.dy.xy;
                        uv.x += axis * 3.3;
                        half4 c = Colour(uv * inv, layer, dx * inv, dy * inv);
                        half4 d = Detail(uv * inv, layer, dx * inv, dy * inv);
                        half4 c2 = Colour(uv * inv2 + 0.41, layer, dx * inv2, dy * inv2);      // big shapes over small ones
                        half4 d2 = Detail(uv * inv2 + 0.41, layer, dx * inv2, dy * inv2);
                        half3 t = PgUnpackXY(d.rg, _NormalStrength);
                        t.xy += (d2.rg * 2.0h - 1.0h) * (_NormalStrength * 0.9h);
                        half mix = 0.35h + 0.35h * s.far;
                        c.rgb = lerp(c.rgb, c2.rgb, mix);
                        c.a = lerp(c.a, c2.a, 0.4h);
                        d.b *= lerp(1.0h, d2.b, 0.7h);
                        half3 n = axis == 0 ? half3(s.n.x * t.z, s.n.y + t.y, s.n.z + t.x)
                                : axis == 1 ? half3(s.n.x + t.x, s.n.y * t.z, s.n.z + t.y)
                                            : half3(s.n.x + t.x, s.n.y + t.y, s.n.z * t.z);
                        w *= exp2(c.a * 3.0h);
                        col += c * w; det += d * w; nrm += n * w; total += w;
                    }
                }
                col /= total; det /= total;
                nrm = normalize(nrm);
            }

            #endif

            // Slow colour drift over tens of metres: sun-bleached and lush patches.
            half3 Macro(half3 albedo, half drift, half plants)
            {
                half3 green = lerp(half3(0.74h, 0.88h, 0.80h), half3(1.22h, 1.10h, 0.84h), drift);
                half3 bare = lerp(half3(0.84h, 0.86h, 0.90h), half3(1.12h, 1.08h, 1.02h), drift);
                return albedo * lerp(1.0h, lerp(bare, green, plants), _MacroStrength);
            }

            void Frag(Varyings input, out half4 outColour : SV_Target0)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 p = input.positionWS - _WorldOffset.xyz;
                half3 n = normalize(input.normalWS);
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float dist = distance(input.positionWS, _WorldSpaceCameraPos);

                half big = PgNoise(p.xz * 0.021 + 7.3);
                half mid = PgNoise(p.xz * 0.11 + 31.7);
                half small = PgNoise(p.xz * 0.63);
                half wobble = mid * 0.45h + small * 0.55h;

                float w[LAYERS];
                Weights(p, n, wobble, w);

                half3 albedo = 0;
                half height = 0.5h, ao = 1.0h, smooth = 0.1h, plants = 0.0h;
                half3 normalWS = n;

            #if defined(PG_LOW_DETAIL)
                int first = 0, second = 0;
                float w1 = -1.0, w2 = -1.0;
                UNITY_UNROLL for (int i = 0; i < LAYERS; i++)
                {
                    float wi = w[i];
                    if (wi > w1) { w2 = w1; second = first; w1 = wi; first = i; }
                    else if (wi > w2) { w2 = wi; second = i; }
                }
                // One projection, along the axis the ground faces most.
                half3 an = abs(n);
                bool side = an.y < 0.62h;
                bool xSide = an.x > an.z;
                float2 q = !side ? p.xz : xSide ? p.zy : p.xy;
                float2 qx = ddx(q), qy = ddy(q);
                // The seam between two projections would give a huge gradient: rebuild it from the position.
                float3 dpx = ddx(p), dpy = ddy(p);
                qx = !side ? dpx.xz : xSide ? dpx.zy : dpx.xy;
                qy = !side ? dpy.xz : xSide ? dpy.zy : dpy.xy;

                float inv = 1.0 / LayerTile(first);
                half4 col = Colour(q * inv, first, qx * inv, qy * inv);
                half4 broad = Colour(q * inv * 0.23 + 0.37, first, qx * inv * 0.23, qy * inv * 0.23);
                col.rgb = lerp(col.rgb, broad.rgb, 0.35h);
                col.rgb *= LayerTint(first);
                plants = first == 0 || first == 1 || first == 5 ? 1.0h : 0.0h;
                UNITY_BRANCH if (w2 > 0.04)
                {
                    inv = 1.0 / LayerTile(second);
                    half4 other = Colour(q * inv, second, qx * inv, qy * inv);
                    other.rgb *= LayerTint(second);
                    half a1 = w1 * w1 * exp2(_HeightBlend * col.a), a2 = w2 * w2 * exp2(_HeightBlend * other.a);
                    half k = a2 / (a1 + a2);
                    col = lerp(col, other, k);
                    plants = lerp(plants, second == 0 || second == 1 || second == 5 ? 1.0h : 0.0h, k);
                }
                albedo = col.rgb * lerp(0.78h, 1.12h, col.a);      // stands in for the missing AO and normals
                height = col.a;
            #else
                Surf s;
                s.p = p; s.dx = ddx(p); s.dy = ddy(p); s.n = n;
                s.pick = saturate((mid * 0.6h + small * 0.4h - 0.5h) * 1.8h + 0.5h);
                s.far = smoothstep(_FarRange.x, _FarRange.y, dist);
                half total = 0.0h;
                height = 0.0h; ao = 0.0h; smooth = 0.0h; normalWS = 0.0h;
                UNITY_LOOP for (int i = 0; i < LAYERS; i++)
                {
                    float wi = w[i];
                    UNITY_BRANCH if (wi > 0.015)
                    {
                        half4 c, d; half3 nn;
                        UNITY_BRANCH if (i == CLIFF || i == PIT) Triplanar(s, i, c, d, nn);
                        else Planar(s, i, c, d, nn);
                        half k = wi * wi * exp2(_HeightBlend * (c.a - 0.5h)) + 1e-4h;
                        albedo += c.rgb * LayerTint(i) * k;
                        height += c.a * k;
                        ao += d.b * k;
                        smooth += d.a * k;
                        normalWS += nn * k;
                        plants += (i == 0 || i == 1 || i == 5) ? k : 0.0h;
                        total += k;
                    }
                }
                half rcpTotal = 1.0h / max(total, 1e-4h);
                albedo *= rcpTotal; height *= rcpTotal; plants *= rcpTotal;
                ao = lerp(1.0h, ao * rcpTotal, _OcclusionStrength);
                smooth *= rcpTotal * _SmoothnessScale;
                // Bumps smaller than a pixel only shimmer: let them fade into the mesh normal far away.
                normalWS = normalize(lerp(normalWS * rcpTotal, n, 0.7h * smoothstep(60.0, 180.0, dist)));
            #endif

                albedo = Macro(albedo, saturate(big * 0.7h + mid * 0.45h - 0.075h), plants);

                // Wet rim along the water: darker, richer, shinier, most of all in the hollows.
                half wetTop = _WaterLine + (wobble - 0.5h) * 0.5h;
                half wet = 1.0 - smoothstep(wetTop - 0.4, wetTop, p.y);
                albedo *= lerp(1.0h, (1.0h - _WetDarken) * lerp(1.0h, albedo / max(PgLuma(albedo), 0.02h), 0.25h), wet);
                smooth = lerp(smooth, 0.80h - 0.35h * height, wet);

                // Snow settles on what faces up, hollows first; stones and blades stay visible until it is deep.
                half snow = saturate(_PgSnow);
                half cover = smoothstep(0.0h, 0.28h, normalWS.y * 0.75h + (1.0h - height) * 0.35h + small * 0.12h - lerp(1.30h, 0.42h, snow)) * step(0.001h, snow);
                albedo = lerp(albedo, half3(0.83h, 0.88h, 0.95h), cover);
                smooth = lerp(smooth, 0.32h, cover);
                ao = lerp(ao, 1.0h, cover * 0.7h);
                normalWS = normalize(lerp(normalWS, n, cover * 0.65h));

                albedo *= _BaseColor.rgb;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDir;
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                        inputData.shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
                    #else
                        inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                    #endif
                #endif
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogAndLight.x);
                inputData.vertexLighting = input.fogAndLight.yzw;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half3 colour;
            #if defined(PG_LOW_DETAIL)
                Light sun = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
                colour = inputData.bakedGI + sun.color * (saturate(dot(normalWS, sun.direction)) * sun.distanceAttenuation * sun.shadowAttenuation);
                #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp = GetAdditionalLight(lightIndex, inputData.positionWS);
                        colour += lamp.color * (lamp.distanceAttenuation * saturate(dot(normalWS, lamp.direction)));
                    LIGHT_LOOP_END
                #endif
                colour = (colour + inputData.vertexLighting) * albedo + _EmissionColor.rgb;
            #else
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = saturate(smooth);
                surface.occlusion = ao;
                surface.emission = _EmissionColor.rgb;
                surface.normalTS = half3(0, 0, 1);
                surface.alpha = 1.0h;
                colour = UniversalFragmentPBR(inputData, surface).rgb;
            #endif

                outColour = half4(MixFog(colour, inputData.fogCoord), 1.0h);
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half Frag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5);
                    return half4(PackFloat2To888(oct), 0.0);
                #else
                    return half4(n, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Simple Lit"
}
