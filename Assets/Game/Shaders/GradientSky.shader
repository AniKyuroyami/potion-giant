Shader "PotionGiant/GradientSky"
{
    // Painted sky: multi-stop gradient, big soft sun, two rows of pre-lit cumulus (sky_cumulus.png), an overcast
    // sheet and high wisps (sky_noise.png). The horizon is always exactly _HorizonColor, which SkyTint keeps equal to the
    // fog colour. Everything between the "core" markers is plain HLSL that is also compiled by the offline preview.
    Properties
    {
        _TopColor ("Top", Color) = (0.30, 0.55, 1.00, 1)
        _HorizonColor ("Horizon (fog colour)", Color) = (0.60, 0.79, 0.96, 1)
        _BottomColor ("Bottom", Color) = (0.50, 0.70, 0.90, 1)
        _SunColor ("Sun colour", Color) = (1, 0.93, 0.76, 1)
        _SunSize ("Sun radius (degrees)", Range(0, 10)) = 3.0
        _CloudCover ("Cloud cover", Range(0, 1)) = 0.15
        _Darkness ("Storm darkness", Range(0, 1)) = 0
        _Haze ("Haze (fog weather)", Range(0, 1)) = 0
        _SkyDrift ("Drift (turns, turns, sheet xy)", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _CumulusTex ("Cumulus: light from right, top, left, alpha", 2D) = "black" {}
        [NoScaleOffset] _NoiseTex ("Noise: sheet, wisps, detail, soft", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ PG_LOW_DETAIL
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _TopColor;
                float4 _HorizonColor;
                float4 _BottomColor;
                float4 _SunColor;
                float4 _SkyDrift;
                float _SunSize;
                float _CloudCover;
                float _Darkness;
                float _Haze;
            CBUFFER_END
            TEXTURE2D(_CumulusTex); SAMPLER(sampler_CumulusTex);
            TEXTURE2D(_NoiseTex);   SAMPLER(sampler_NoiseTex);
            #define TEX(name, uv) SAMPLE_TEXTURE2D(name, sampler##name, uv)
            #define TEXLOD(name, uv, lod) SAMPLE_TEXTURE2D_LOD(name, sampler##name, uv, lod)

            // <core>
            // Light on a baked cumulus texel. tex rgb = light arriving from the right, from above, from the left.
            float3 CumulusColor(float4 tex, float3 d, float3 l, float3 right, float3 sunCol, float3 fogCol, float3 topCol)
            {
                float lr = dot(l, right);
                float lt = max(l.y, 0.15);
                float w = abs(lr) + lt;
                float light = (tex.r * max(lr, 0.0) + tex.b * max(-lr, 0.0) + tex.g * lt) / w;
                float toward = dot(d, l);                                   // 1 = looking at the sun
                light = lerp(light, 0.30 + 0.70 * light, saturate(-toward) * 0.8);   // sun behind the viewer: flat and bright
                light = light * light * (1.6 - 0.6 * light);
                float bright = 1.0 - _Darkness;
                // Bright days: white tops, blue-lilac undersides. Storms: slate bellies, dull grey tops.
                float3 shade = lerp(fogCol * 0.34, lerp(fogCol, topCol, 0.35) * float3(0.74, 0.74, 0.80), bright);
                float3 lit = lerp(fogCol * 1.25, sunCol * 1.02 + float3(0.05, 0.06, 0.08), bright);
                lit = lerp(lit, fogCol * 1.12 + 0.02, saturate(_CloudCover * 1.2 - 0.2) * bright);
                float3 c = lerp(shade, lit, light);
                // Silver lining where a thin edge stands in front of the sun.
                float edge = tex.a * (1.0 - tex.a) * 4.0;
                c += sunCol * edge * pow(saturate(toward), 10.0) * 1.2 * bright;
                return c;
            }

            float3 PgSky(float3 d, float3 l, float3 lightCol, float radPerPixel)
            {
                float3 fogCol = _HorizonColor.rgb;
                float3 topCol = _TopColor.rgb;
                float y = max(d.y, 0.0);
                float sunPower = saturate(dot(lightCol, float3(0.3, 0.59, 0.11)) * 1.25 - 0.35) * (1.0 - _Darkness);
                float cover = saturate(_CloudCover);
                float sd = dot(d, l);

                // Gradient: pale haze, clear turquoise-blue, deep zenith.
                float3 midCol = lerp(fogCol, topCol, 0.55) * float3(0.94, 1.03, 1.02);
                float3 col = lerp(fogCol, midCol, smoothstep(0.0, 0.30, y));
                col = lerp(col, topCol, smoothstep(0.12, 0.80, y));
                col *= 1.0 - 0.14 * y * y;

                // Sun: warm bloom around it, soft halo, disc. Clouds are laid over it.
                float glow = pow(saturate(sd), 5.0) * 0.10 + pow(saturate(sd), 28.0) * 0.22 + pow(saturate(sd), 220.0) * 0.55;
                float edge = cos(radians(_SunSize));
                float disc = smoothstep(edge - 0.00075, edge + 0.00045, sd);
                float3 sunCol = _SunColor.rgb;
                col += sunCol * (glow + disc * 2.6) * sunPower * (1.0 - 0.75 * cover);

                // Sheet coordinates: a plane above the viewer, curved down a little at the horizon.
                float2 plane = d.xz / (y + 0.16);

                #ifndef PG_LOW_DETAIL
                // High wisps.
                float2 wuv = float2(plane.x * 0.8 + plane.y * 0.6, plane.y * 0.8 - plane.x * 0.6);
                float wisp = TEX(_NoiseTex, wuv * float2(0.085, 0.12) + _SkyDrift.zw * 0.5 + float2(0.18, 0.30)).g;
                float wispA = wisp * 0.62 * smoothstep(0.10, 0.45, y) * (1.0 - cover);
                col = lerp(col, lerp(fogCol, float3(1.0, 1.0, 1.0), 0.75) + sunCol * glow * 0.6, wispA);
                #endif

                // Overcast sheet: opens and closes with the cover, dark rolling bellies in a storm.
                float2 suv = plane * 0.115 + _SkyDrift.zw;
                float4 s0 = TEX(_NoiseTex, suv);
                #ifdef PG_LOW_DETAIL
                float n = s0.r;
                float relief = (s0.r - s0.a) * 1.4 + 0.5;
                #else
                float n = s0.r * 0.72 + TEX(_NoiseTex, suv * 2.7 + _SkyDrift.wz * 1.7).r * 0.28;
                float nSun = TEX(_NoiseTex, suv + l.xz * 0.030).r * 0.72 + s0.a * 0.28;
                float relief = saturate(0.5 + (n - nSun) * 1.5);
                #endif
                float threshold = 1.02 - cover * 1.15;
                float sheet = smoothstep(threshold, threshold + 0.42, n + cover * cover * 0.30) * smoothstep(0.0, 0.16, y);
                float thick = saturate((n - 0.35) * 1.5);
                float3 sheetLit = lerp(lerp(fogCol, float3(1.0, 1.0, 1.0), 0.16), fogCol * 1.30, _Darkness);
                float3 sheetShade = lerp(fogCol * 0.80, fogCol * 0.26, _Darkness);
                float3 sheetCol = lerp(sheetLit, sheetShade, saturate(thick * (0.75 + 0.45 * _Darkness) - (relief - 0.5) * (0.8 + 0.5 * _Darkness)));
                sheetCol += sunCol * pow(saturate(sd), 12.0) * (1.0 - thick) * 0.35 * (1.0 - _Darkness);
                col = lerp(col, sheetCol, sheet);

                // Cumulus. The band covers half a turn, so it repeats once behind the viewer.
                float flatLen = max(length(d.xz), 1e-4);
                float elev = atan2(d.y, flatLen);
                float turn = atan2(d.x, d.z) * 0.31830989;                    // -1..1, whole steps tile
                float3 right = float3(d.z, 0.0, -d.x) / flatLen;
                float lod = max(0.0, log2(max(radPerPixel, 1e-6) * 1304.0));
                float gone = smoothstep(0.85, 0.35, _Haze);

                #ifndef PG_LOW_DETAIL
                // Far row: half the size, sunk into the haze.
                float2 fuv = float2(turn * 2.0 + 0.37 + _SkyDrift.y, elev * 2.65 - 0.055);
                float4 far = TEXLOD(_CumulusTex, fuv, lod + 1.0);
                far.a *= step(0.0, fuv.y) * step(fuv.y, 1.0) * gone * 0.92;
                float3 farCol = lerp(CumulusColor(far, d, l, right, sunCol, fogCol, topCol), fogCol, 0.50);
                col = lerp(col, farCol, far.a * (1.0 - 0.6 * sheet));
                #endif

                float2 cuv = float2(turn + _SkyDrift.x, elev * 1.22 - 0.045);
                #ifndef PG_LOW_DETAIL
                // Fine noise frays the edges and keeps them crisp at any resolution.
                float detail = TEX(_NoiseTex, cuv * float2(14.0, 3.6) + _SkyDrift.zw * 3.0).b - 0.5;
                cuv += detail * float2(0.0016, 0.0062);
                #else
                float detail = 0.0;
                #endif
                float4 cum = TEXLOD(_CumulusTex, cuv, lod);
                cum.a = saturate(cum.a + detail * 1.1 * cum.a * (1.0 - cum.a) * 2.0);
                cum.a *= step(0.0, cuv.y) * step(cuv.y, 1.0) * gone;
                float3 cumCol = CumulusColor(cum, d, l, right, sunCol, fogCol, topCol);
                cumCol = lerp(cumCol, fogCol, 0.55 * smoothstep(0.20, 0.04, y));
                col = lerp(col, cumCol, cum.a * (1.0 - 0.45 * sheet * (1.0 - _Darkness)));

                // Haze: exactly the fog colour at and below the horizon, taller in fog weather.
                float top = lerp(0.13, 1.6, _Haze * _Haze);
                float haze = 1.0 - smoothstep(0.012, top, d.y);
                haze = lerp(haze * haze, 1.0, _Haze * 0.5);
                haze = max(haze, 1.0 - smoothstep(0.010, 0.030, d.y));
                col = lerp(col, fogCol, saturate(haze));
                // Below the horizon (only seen past the edge of the sea): fog, then the darker ground colour.
                return lerp(col, _BottomColor.rgb, smoothstep(0.25, 0.8, -d.y));
            }
            // </core>

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float rad = max(length(ddx(d)), length(ddy(d)));
                return half4(PgSky(d, normalize(_MainLightPosition.xyz), _MainLightColor.rgb, rad), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
