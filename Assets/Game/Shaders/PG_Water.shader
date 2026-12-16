Shader "PotionGiant/Water"
{
    // The sea, the flood (the same disc raised), the ice and the acid water: one shader, three looks (_Mode).
    // Colour comes from the real water depth: the camera depth texture where the quality level has one, otherwise the
    // baked ground height (water_shore.png), so shallows and shoreline foam work on every device.
    // Everything between the "core" markers is plain HLSL that is also compiled by the offline preview.
    Properties
    {
        [KeywordEnum(Water, Ice, Acid)] _Mode ("Look", Float) = 0
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ShallowColor ("Shallow", Color) = (0.22, 0.78, 0.76, 1)
        _DeepColor ("Deep", Color) = (0.03, 0.24, 0.46, 1)
        _FloodColor ("Deep colour of a high flood", Color) = (0.05, 0.25, 0.32, 1)
        _FoamColor ("Foam", Color) = (0.96, 0.99, 1, 1)
        _GlowColor ("Glow (acid)", Color) = (0, 0, 0, 1)
        _Clarity ("Clarity (m)", Range(0.3, 12)) = 4
        _DepthFade ("Shallow to deep (m)", Range(0.5, 20)) = 5
        _FoamDepth ("Foam depth (m)", Range(0.05, 3)) = 0.7
        _NormalStrength ("Ripple strength", Range(0, 2)) = 1
        _WaveHeight ("Wave height (m)", Range(0, 0.3)) = 0.12
        _Refraction ("Refraction", Range(0, 0.2)) = 0.06
        _SunSpec ("Sun glitter", Range(0, 4)) = 1.6
        [NoScaleOffset] _RippleTex ("Ripples: normal xy, height, crest", 2D) = "gray" {}
        [NoScaleOffset] _FoamTex ("Foam web, caustics, soft noise, bubbles", 2D) = "black" {}
        [NoScaleOffset] _SurfTex ("Ice: cracks, frost, snow, specks / Acid: bubbles", 2D) = "black" {}
        [NoScaleOffset] _ShoreTex ("Ground height (16 bit in RG)", 2D) = "black" {}
        [NoScaleOffset] _SkyTex ("Cumulus, for the reflection", 2D) = "black" {}
    }
    SubShader
    {
        // Drawn before the other transparent things so warning rings, smoke and spray always show on top of it.
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _MODE_WATER _MODE_ICE _MODE_ACID
            #pragma multi_compile _ PG_LOW_DETAIL
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _FloodColor;
                float4 _FoamColor;
                float4 _GlowColor;
                float _Clarity;
                float _DepthFade;
                float _FoamDepth;
                float _NormalStrength;
                float _WaveHeight;
                float _Refraction;
                float _SunSpec;
            CBUFFER_END
            TEXTURE2D(_RippleTex); SAMPLER(sampler_RippleTex);
            TEXTURE2D(_FoamTex);   SAMPLER(sampler_FoamTex);
            TEXTURE2D(_SurfTex);   SAMPLER(sampler_SurfTex);
            TEXTURE2D(_ShoreTex);  SAMPLER(sampler_ShoreTex);
            TEXTURE2D(_SkyTex);    SAMPLER(sampler_SkyTex);
            #define TEX(name, uv) SAMPLE_TEXTURE2D(name, sampler##name, uv)
            #define TEXLOD(name, uv, lod) SAMPLE_TEXTURE2D_LOD(name, sampler##name, uv, lod)

            // Set by the game (all optional): _PgWind xyz = direction * speed, w = gust; the rest comes from SkyTint.
            float4 _PgWind;
            float4 _PgSkyTop;        // rgb zenith colour, w = 1 when set
            float4 _PgSkyDrift;      // x = cumulus drift, y = cloud cover, z = darkness
            float4 _PgSceneTextures; // x = depth texture on, y = opaque texture on, w = 1 when set

            float SceneEye(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
                return unity_OrthoParams.w == 0.0 ? LinearEyeDepth(raw, _ZBufferParams) : 1e5;
            }
            float3 SceneColor(float2 uv) { return SampleSceneColor(uv); }
            bool HasSceneDepth()
            {
                return _CameraDepthTexture_TexelSize.z > 16.0 && (_PgSceneTextures.w < 0.5 || _PgSceneTextures.x > 0.5) && unity_OrthoParams.w == 0.0;
            }
            bool HasSceneColor() { return _CameraOpaqueTexture_TexelSize.z > 16.0 && (_PgSceneTextures.w < 0.5 || _PgSceneTextures.y > 0.5); }

            // <core>
            struct WaterIn
            {
                float3 posWS; float3 camWS; float2 screenUV; float eye;     // eye = view depth of the surface
                float3 sunDir; float3 sunCol; float3 ambient; float3 horizon; float3 zenith;
                float level; float time; float gust; float2 windDir; float shadow;
            };

            float GroundHeight(float2 p)
            {
                float2 rg = TEXLOD(_ShoreTex, (p + 172.0) / 344.0, 0.0).rg;
                return dot(rg, float2(65280.0, 255.0)) / 65535.0 * 32.0 - 12.0;
            }

            // Four long, low swells. Returns height in metres (about -0.12..0.12 at full strength) and the slope.
            float3 Swell(float2 p, float t)
            {
                float4 ph = float4(dot(p, float2(0.342, 0.146)), dot(p, float2(-0.231, 0.522)), dot(p, float2(0.790, -0.342)), dot(p, float2(0.480, 1.140)));
                ph += t * float4(0.90, 1.15, 1.55, 1.85);
                float4 a = float4(0.38, 0.29, 0.20, 0.13);
                float4 s = sin(ph), c = cos(ph) * a;
                float2 g = float2(dot(c, float4(0.342, -0.231, 0.790, 0.480)), dot(c, float4(0.146, 0.522, -0.342, 1.140)));
                return float3(dot(s, a), g.x, g.y);
            }

            float3 SkyReflection(float3 r, WaterIn i)
            {
                float y = saturate(abs(r.y));
                float3 c = lerp(i.horizon, i.zenith, smoothstep(0.0, 0.75, y));
                #ifndef PG_LOW_DETAIL
                // Mirror the cumulus of the sky (same mapping as GradientSky).
                float turn = atan2(r.x, r.z) * 0.31830989;
                float elev = atan2(y, max(length(r.xz), 1e-4));
                float2 uv = float2(turn + _PgSkyDrift.x, elev * 1.22 - 0.045);
                float4 k = TEXLOD(_SkyTex, uv, 3.0);
                float light = dot(k.rgb, float3(0.3, 0.4, 0.3));
                float3 cloud = lerp(i.horizon * 0.62, i.horizon * 0.55 + i.sunCol * 0.42, light) * (1.0 - 0.45 * _PgSkyDrift.z);
                c = lerp(c, cloud, k.a * step(uv.y, 1.0) * 0.8);
                #endif
                return c;
            }

            float3 FlowNormal(float2 p, float t, float fade, WaterIn i, out float crest, out float height)
            {
                float2 w = i.windDir;
                #ifdef PG_LOW_DETAIL
                float4 a = TEX(_RippleTex, p / 7.0 + w * t * 0.045);
                float2 n = (a.xy * 2.0 - 1.0) * 1.1;
                crest = a.a; height = a.b;
                #else
                float4 a = TEX(_RippleTex, p / 8.5 + w * t * 0.040);
                float2 q = float2(p.x * 0.766 - p.y * 0.643, p.x * 0.643 + p.y * 0.766);
                float4 b = TEX(_RippleTex, q / 3.7 + float2(w.y, -w.x) * t * 0.050 + w * t * 0.055);
                float2 bn = b.xy * 2.0 - 1.0;
                bn = float2(bn.x * 0.766 + bn.y * 0.643, -bn.x * 0.643 + bn.y * 0.766);
                float4 c = TEX(_RippleTex, p.yx / 31.0 - w.yx * t * 0.016);
                float2 n = (a.xy * 2.0 - 1.0) * 0.85 + bn * 0.60 * fade + (c.yx * 2.0 - 1.0) * 0.75;
                crest = saturate(a.a * 0.6 + b.a * 0.35 + c.a * 0.35);
                height = a.b * 0.6 + b.b * 0.4;
                #endif
                return float3(n.x, 1.0, n.y);
            }

            // Bubbles that swell and pop, from one sample. Returns (rim, inside, normal xy).
            float4 Bubbles(float2 uv, float t)
            {
                float4 b = TEX(_SurfTex, uv);
                float life = frac(t * (0.16 + 0.14 * b.g) + b.g * 7.31);
                float grow = sqrt(life) * smoothstep(1.0, 0.965, life);
                float d = b.r * 1.25;
                float r = 0.92 * grow;
                float inside = smoothstep(r, r - 0.10, d) * step(0.08, r);
                float rim = smoothstep(r - 0.30, r - 0.06, d) * inside;
                float pop = smoothstep(0.965, 0.975, life) * smoothstep(1.0, 0.98, life) * smoothstep(0.16, 0.06, abs(d - 0.95));
                float2 n = (b.ba * 2.0 - 1.0) * 1.25 / max(r, 0.15);
                return float4(max(rim, pop), inside, n * inside);
            }

            // Output is premultiplied: rgb already weighted, a = how much of the background is covered.
            float4 ShadeWater(WaterIn i)
            {
                float3 toCam = i.camWS - i.posWS;
                float dist = max(length(toCam), 1e-3);
                float3 v = toCam / dist;
                bool under = v.y < 0.0;
                float t = i.time;
                float2 p = i.posWS.xz;
                float rage = saturate(i.level / 6.0) * 0.75 + 0.35 * i.gust;       // a risen flood or a gale is rougher
                float fade = saturate(1.0 - dist / 90.0);
                float3 sun = i.sunCol * i.shadow;

                // ---- surface normal
                float crest, height;
                float3 flow = FlowNormal(p, t, fade, i, crest, height);
                float3 swell = Swell(p, t) * _WaveHeight;
                float bump = _NormalStrength * (0.34 + 0.20 * rage) / (1.0 + dist * 0.006);
                float3 n = normalize(float3(flow.x * bump - swell.y, 1.0, flow.z * bump - swell.z));

                float4 bub = float4(0.0, 0.0, 0.0, 0.0);
                #ifdef _MODE_ACID
                bub = Bubbles(p / 7.5 + n.xz * 0.01, t);
                #ifndef PG_LOW_DETAIL
                float4 bub2 = Bubbles(float2(p.y, -p.x) / 3.1 + 0.37, t * 1.3);
                bub = lerp(bub2 * fade, bub, bub.y);
                #endif
                bub *= smoothstep(120.0, 40.0, dist);
                n = normalize(n + float3(bub.z, 0.0, bub.w) * 0.55);
                #endif

                // ---- how deep is it here
                bool hasDepth = HasSceneDepth();
                float eyeScale = dist / max(i.eye, 1e-3);
                float ground = i.level - GroundHeight(p);
                float through;      // metres of water along the view ray
                float depth;        // metres straight down
                float2 uv = i.screenUV;
                float3 bed = i.posWS - float3(0.0, max(ground, 0.0), 0.0);
                if (hasDepth)
                {
                    float back = SceneEye(uv);
                    through = max(back - i.eye, 0.0) * eyeScale;
                    depth = through * abs(v.y);
                }
                else
                {
                    depth = max(ground, 0.0);
                    through = depth / max(abs(v.y), 0.12);
                }
                float contact = depth;                                   // unrefracted: foam sticks to what it touches
                #ifndef PG_LOW_DETAIL
                if (hasDepth)
                {
                    float2 shifted = saturate(uv + n.xz * float2(1.0, 1.0) * _Refraction * saturate(through * 0.6) * (under ? 1.6 : 1.0) / (1.0 + dist * 0.05));
                    float back = SceneEye(shifted);
                    if (back > i.eye + 0.02)
                    {
                        uv = shifted;
                        through = (back - i.eye) * eyeScale;
                        depth = through * abs(v.y);
                    }
                    bed = i.camWS - v * (dist + through);
                }
                #endif

                // ---- what is under the surface
                float murk = 1.0 + 0.8 * saturate(i.level / 5.0);
                float3 deepCol = lerp(_DeepColor.rgb, _FloodColor.rgb, saturate(i.level / 5.0) * 0.8);
                float blend = 1.0 - exp(-depth * murk / _DepthFade);
                float3 scatter = lerp(_ShallowColor.rgb, deepCol, smoothstep(0.0, 1.0, blend));
                float3 light = i.ambient * 0.75 + sun * (0.18 + 0.42 * saturate(i.sunDir.y));
                // Light shining through the wave tops.
                float through01 = pow(saturate(dot(v, -normalize(float3(i.sunDir.x, -0.25, i.sunDir.z)))), 3.0);
                scatter += _ShallowColor.rgb * (saturate(height - 0.35) * (0.10 + 0.22 * rage) + saturate(swell.x * 4.0) * 0.12) * (0.6 + through01);
                scatter *= light * _BaseColor.rgb;
                float3 transmit = exp(-through * murk / _Clarity * float3(1.7, 0.75, 0.62));

                #ifdef _MODE_ACID
                // Sick glow welling up in slow swirls.
                float2 sw = p / 13.0 + n.xz * 0.05;
                float ooze = TEX(_FoamTex, sw + float2(t * 0.010, -t * 0.007)).b;
                scatter += _GlowColor.rgb * (0.18 + 0.95 * smoothstep(0.45, 0.85, ooze) + 0.5 * exp(-contact * 0.9));
                scatter += _GlowColor.rgb * (bub.x * 1.3 + bub.y * 0.35);
                #endif

                // Caustics dancing on the bed.
                #if !defined(PG_LOW_DETAIL) && !defined(_MODE_ACID)
                float3 caustic = float3(0.0, 0.0, 0.0);
                if (!under)
                {
                    float2 cu = (bed.xz + i.sunDir.xz * depth * 0.5) / 5.2 + n.xz * 0.03;
                    float k = min(TEX(_FoamTex, cu + float2(t * 0.021, t * 0.013)).g, TEX(_FoamTex, float2(-cu.y, cu.x) * 0.83 - float2(t * 0.017, -t * 0.019)).g * 1.35);
                    caustic = sun * k * 1.5 * smoothstep(0.02, 0.45, depth) * exp(-depth * 0.42 * murk) * saturate(1.2 - dist / 70.0);
                }
                #endif

                bool hasColor = HasSceneColor();
                #ifdef PG_LOW_DETAIL
                hasColor = false;
                #endif
                float3 body;
                float cover;
                if (hasColor)
                {
                    float3 scene = SceneColor(uv);
                    #if !defined(PG_LOW_DETAIL) && !defined(_MODE_ACID)
                    scene *= 1.0 + caustic * 1.6;
                    #endif
                    body = scene * transmit + scatter * (1.0 - transmit);
                    cover = 1.0;
                }
                else
                {
                    cover = 1.0 - dot(transmit, float3(0.30, 0.40, 0.30));
                    body = scatter * cover;
                    #if !defined(PG_LOW_DETAIL) && !defined(_MODE_ACID)
                    body += caustic * _ShallowColor.rgb * 0.30;
                    #endif
                }

                // ---- reflection and sun
                float3 calm = normalize(float3(n.x * 0.55, 1.0, n.z * 0.55));
                float nv = saturate(abs(dot(v, calm)));
                float fresnel = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
                float3 refl = reflect(-v, calm);
                float3 spec = float3(0.0, 0.0, 0.0);
                float3 col;

                if (!under)
                {
                    fresnel *= 0.82;
                    col = body * (1.0 - fresnel) + SkyReflection(refl, i) * fresnel;
                    cover = cover * (1.0 - fresnel) + fresnel;
                    float3 h = normalize(v + i.sunDir);
                    float nh = saturate(dot(n, h));
                    float far01 = saturate(dist / 160.0);
                    float tight = pow(nh, lerp(520.0, 190.0, far01)) * 5.0;
                    float wide = pow(nh, 48.0) * 0.20;
                    spec = sun * (tight + wide) * _SunSpec * (0.35 + 0.65 * smoothstep(0.35, 0.75, height));
                }
                else
                {
                    // From below: a bright round window to the sky, a dark mirror around it.
                    float c = saturate(abs(dot(v, normalize(float3(n.x * 0.8, 1.0, n.z * 0.8)))));
                    float s2 = 1.77 * (1.0 - c * c);
                    float window = 1.0 - smoothstep(0.72, 1.05, s2);
                    float3 skyCol = lerp(i.horizon, i.zenith, 0.45) * float3(0.62, 0.95, 0.95);
                    if (hasColor) skyCol = lerp(skyCol, SceneColor(uv), 0.65) * float3(0.70, 0.98, 0.96);
                    float3 mirror = (deepCol * 0.75 + _ShallowColor.rgb * 0.28 * smoothstep(0.3, 0.9, height)) * light * _BaseColor.rgb;
                    col = lerp(mirror, skyCol, window);
                    float sunUp = pow(saturate(dot(-v, normalize(i.sunDir + float3(n.x, 0.0, n.z) * 0.9))), 60.0);
                    spec = sun * (sunUp * 2.5 + smoothstep(0.70, 1.0, crest) * 0.10 * window);
                    #ifdef _MODE_ACID
                    col += _GlowColor.rgb * 0.35;
                    #endif
                    cover = 1.0;
                }

                // ---- foam: a lacy collar on everything the water touches, rolling lines in the shallows, whitecaps
                float shoreDepth = hasDepth ? min(contact, max(ground, contact * 0.25)) : contact;
                float4 f0 = TEX(_FoamTex, p / 5.5 + i.windDir * t * 0.020 + n.xz * 0.035);
                #ifdef PG_LOW_DETAIL
                float web = f0.r;
                #else
                float web = max(f0.r, TEX(_FoamTex, float2(p.y, -p.x) / 3.1 - i.windDir * t * 0.028 + n.zx * 0.03).r * 0.85);
                #endif
                float reach = _FoamDepth * (1.0 + 0.8 * rage);
                float wash = 0.5 + 0.5 * sin(t * 0.9 + f0.b * 5.0 + p.x * 0.10 + p.y * 0.07);   // the water breathes in and out
                float collar = 1.0 - saturate(contact / (reach * (0.55 + 0.45 * wash)));
                float roll = frac(shoreDepth / (reach * 1.7) + t * 0.11 + f0.b * 0.35);
                float lines = smoothstep(0.62, 0.95, roll) * smoothstep(1.0, 0.96, roll) * (1.0 - saturate(shoreDepth / (reach * 3.6)));
                float caps = smoothstep(0.62 - 0.20 * rage, 1.0, crest + swell.x * 2.2) * (0.18 + 0.75 * rage) * smoothstep(0.35, 0.8, f0.b + 0.35 * rage);
                float need = saturate(max(collar * 1.15, max(lines * 0.62, caps * 0.75)));
                float foam = smoothstep(1.0 - need, 1.0 - need + 0.28, web * 0.92 + 0.04) * saturate(need * 5.0);
                foam = max(foam, smoothstep(0.80, 0.97, collar + (web - 0.5) * 0.25));
                foam *= saturate(1.25 - dist / 260.0);
                if (under) foam *= 0.45;
                float3 foamCol = _FoamColor.rgb * (i.ambient * 0.80 + sun * (0.30 + 0.45 * saturate(dot(n, i.sunDir)))) * (0.84 + 0.16 * web);
                #ifdef _MODE_ACID
                foamCol += _GlowColor.rgb * 0.30;
                foam = saturate(foam + bub.x * 0.35);
                #endif

                col = lerp(col + spec * (1.0 - foam), foamCol, foam * 0.94);
                cover = saturate(lerp(cover, 1.0, foam * 0.94) + dot(spec, float3(0.2, 0.2, 0.2)));

                // Melt into the beach instead of cutting it with a hard line.
                float lip = hasDepth ? saturate(contact / 0.10) : saturate(ground / 0.16 + 0.15);
                return float4(col * lip, cover * lip);
            }

            float4 ShadeIce(WaterIn i)
            {
                float3 toCam = i.camWS - i.posWS;
                float dist = max(length(toCam), 1e-3);
                float3 v = toCam / dist;
                float2 p = i.posWS.xz;
                float3 sun = i.sunCol * i.shadow;
                float fade = saturate(1.0 - dist / 110.0);

                float4 a = TEX(_SurfTex, p / 11.0);
                float2 slope = v.xz / max(abs(v.y), 0.25);                          // parallax: look into the ice
                #ifdef PG_LOW_DETAIL
                float crack = a.r;
                float deepCrack = 0.0;
                float frost = a.g;
                float snowN = a.b;
                float2 rip = float2(0.0, 0.0);
                float speck = 0.0;
                #else
                float4 b = TEX(_SurfTex, (p - slope * 0.22).yx / 17.0 + 0.31);
                float4 c = TEX(_SurfTex, (p - slope * 0.55) / 23.0 + 0.63);
                float4 f = TEX(_SurfTex, p / 3.3);
                float crack = a.r;
                float deepCrack = max(b.r * 0.65, c.r * 0.38);
                float frost = a.g * 0.45 + f.g * 0.55;
                float snowN = a.b * 0.72 + c.g * 0.12 + f.b * 0.16;
                float2 rip = TEX(_RippleTex, p / 9.0).xy * 2.0 - 1.0;
                float speck = b.a * 0.8;
                #endif

                bool hasDepth = HasSceneDepth();
                float ground = i.level - GroundHeight(p);
                float contact = max(ground, 0.0);
                float through = contact / max(abs(v.y), 0.15);
                if (hasDepth)
                {
                    through = max(SceneEye(i.screenUV) - i.eye, 0.0) * dist / max(i.eye, 1e-3);
                    contact = through * abs(v.y);
                }

                // Snow drifts: patches on the open ice, packed along every shore and wall.
                float bank = 1.0 - saturate(contact / 0.9);
                float snow = smoothstep(0.50, 0.72, snowN + bank * 0.55 + (frost - 0.5) * 0.10);
                float3 n = normalize(float3(rip.x * 0.16 + (frost - 0.5) * 0.05, 1.0, rip.y * 0.16 - (frost - 0.5) * 0.05));
                n = normalize(lerp(n, float3(rip.x * 0.30, 1.0, rip.y * 0.30), snow));

                float3 light = i.ambient * 0.95 + sun * (0.22 + 0.55 * saturate(dot(n, i.sunDir)));
                float blend = 1.0 - exp(-through / _DepthFade);
                float3 ice = lerp(_ShallowColor.rgb, _DeepColor.rgb, blend);
                ice = lerp(ice, _FoamColor.rgb * float3(0.78, 0.92, 1.0), smoothstep(0.35, 0.95, frost) * 0.38);
                ice += float3(0.55, 0.80, 0.92) * deepCrack * 0.42 + speck * 0.25;
                ice *= light * _BaseColor.rgb;

                float cover = saturate(0.80 + 0.2 * blend);
                #ifndef PG_LOW_DETAIL
                if (HasSceneColor())
                {
                    float3 t3 = exp(-through / _Clarity * float3(1.8, 0.8, 0.6)) * 0.55;
                    ice = ice * (1.0 - t3 * 0.75) + SceneColor(saturate(i.screenUV + (n.xz + (frost - 0.5) * 0.15) * _Refraction)) * t3;
                    cover = 1.0;
                }
                #endif
                // White fracture lines with a dark edge on one side, which reads as thickness.
                ice = lerp(ice, _FoamColor.rgb * light * 1.05, saturate(crack * 1.15) * 0.85);

                float nv = saturate(abs(dot(v, n)));
                float fresnel = (0.04 + 0.90 * pow(1.0 - nv, 5.0)) * (1.0 - 0.45 * smoothstep(0.4, 0.9, frost)) * 0.8;
                float3 col = ice * (1.0 - fresnel) + SkyReflection(reflect(-v, n), i) * fresnel;
                float3 h = normalize(v + i.sunDir);
                float nh = saturate(dot(n, h));
                col += sun * (pow(nh, 260.0) * 2.6 + pow(nh, 30.0) * 0.16) * _SunSpec * (1.0 - crack * 0.6);

                float3 snowCol = float3(0.93, 0.96, 1.0) * (i.ambient * 1.0 + sun * (0.20 + 0.55 * saturate(dot(n, i.sunDir)))) * (0.90 + 0.14 * frost);
                // Sparkle in the snow.
                snowCol += sun * smoothstep(0.93, 1.0, frost) * fade * 0.5;
                col = lerp(col, snowCol, snow * 0.96);
                cover = lerp(saturate(cover + fresnel), 1.0, snow);
                if (v.y < 0.0) col = lerp(_DeepColor.rgb, _ShallowColor.rgb, 0.35 + 0.4 * frost) * light * 0.8 + crack * light * 0.35;
                float lip = saturate((hasDepth ? contact : ground) / 0.06 + 0.2);
                return float4(col * cover * lip, cover * lip);
            }
            // </core>

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                #ifndef _MODE_ICE
                // Waves fade out with distance, so the coarse outer rings of the disc stay flat and never pop.
                float d = distance(ws.xz, _WorldSpaceCameraPos.xz);
                ws.y += Swell(ws.xz, _Time.y).x * _WaveHeight * saturate(1.4 - d / 90.0);
                #endif
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings v) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
                WaterIn i;
                i.posWS = v.positionWS;
                i.camWS = GetCameraPositionWS();
                i.screenUV = v.screenPos.xy / v.screenPos.w;
                i.eye = v.screenPos.w;
                #ifdef PG_LOW_DETAIL
                Light mainLight = GetMainLight();
                i.shadow = 1.0;
                #else
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(v.positionWS));
                i.shadow = mainLight.shadowAttenuation;
                #endif
                i.sunDir = mainLight.direction;
                i.sunCol = mainLight.color;
                i.ambient = SampleSH(float3(0.0, 1.0, 0.0));
                i.horizon = unity_FogColor.rgb;
                i.zenith = _PgSkyTop.w > 0.5 ? _PgSkyTop.rgb : unity_FogColor.rgb * float3(0.23, 0.47, 1.05);
                i.level = UNITY_MATRIX_M._m13;
                i.time = _Time.y;
                i.gust = saturate(_PgWind.w);
                float wl = length(_PgWind.xz);
                i.windDir = wl > 0.01 ? _PgWind.xz / wl : float2(0.94, 0.34);
                #ifdef _MODE_ICE
                float4 c = ShadeIce(i);
                #else
                float4 c = ShadeWater(i);
                #endif
                // Fog per pixel (the disc has very large triangles far out), premultiplied like everything else.
                float fogFactor = ComputeFogFactorZ0ToFar(max(i.eye - _ProjectionParams.y, 0.0));
                c.rgb = MixFogColor(c.rgb, unity_FogColor.rgb * c.a, fogFactor);
                return half4(c);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
