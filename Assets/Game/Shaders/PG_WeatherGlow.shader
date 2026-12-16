// The warning on the ground before a storm bolt lands, and the flash when it does: an amber ring with a filling disc,
// electric veins crawling inwards and a low wall of light, all in one mesh draped over the terrain by WeatherLightning.
// Amber is the game's colour for "lightning lands here", the same as the yellow potion's circles. Additive, not fogged.
// Mesh: uv = (0 centre .. 1 ring .. 1.15 rim, angle 0..1), uv2.x = 0 on the ground, 0..1 up the wall of light.
Shader "PotionGiant/WeatherGlow"
{
    Properties
    {
        [HDR] _RingColor ("Ring", Color) = (2.2, 1.45, 0.25, 1)
        [HDR] _VeinColor ("Veins and flash", Color) = (1.1, 1.6, 2.8, 1)
        // Driven by WeatherLightning: x = warning 0..1 (1 = it lands now), y = flash 0..1, z = fade 0..1
        _State ("State", Vector) = (0.6, 0, 1, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeatherGlow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, Zero One
            ZWrite Off
            Cull Off
            Offset -2, -2

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RingColor;
                half4 _VeinColor;
                float4 _State;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;      // radius, angle, wall height, beat
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                float warn = saturate(_State.x);
                // The beat gets faster as the strike gets closer.
                float beat = 0.5 + 0.5 * sin(6.2832 * (warn * 2.5 + warn * warn * 5.0));
                o.uv = float4(v.uv, v.uv2.x, beat);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = i.uv.x;
                float angle = i.uv.y * 6.2832;
                half warn = saturate((half)_State.x);
                half flash = saturate((half)_State.y);

                half ring = smoothstep(0.14, 0.02, (half)abs(r - 1.0));
                half disc = smoothstep(0.03, -0.03, (half)(r - warn)) * step(r, 1.0);      // reaches the ring when the bolt lands

                // Veins: a few crooked spokes running from the ring to the centre, jumping about.
                float jump = floor(_Time.y * 16.0);
                float bend = sin(r * 9.0 + jump * 2.1) * 0.35 + sin(r * 21.0 - jump * 3.7) * 0.16;
                float spoke = abs(sin(angle * 3.5 + bend + jump * 1.3));
                half vein = smoothstep(0.10, 0.0, (half)(spoke * max(r, 0.12))) * smoothstep(1.0, 0.75, (half)r) * smoothstep(0.02, 0.25, (half)r);

                half wall = (half)i.uv.z;
                half onWall = step(0.001, wall);
                half3 ground = _RingColor.rgb * (ring * lerp(0.55, 1.0, i.uv.w) + disc * (0.16 + 0.30 * warn * warn))
                             + _VeinColor.rgb * (vein * (0.25 + 0.75 * warn) * warn)
                             + _VeinColor.rgb * (flash * saturate(1.15 - r) * 1.6);
                half3 side = (_RingColor.rgb * lerp(0.20, 0.50, i.uv.w) + _VeinColor.rgb * flash) * ((1.0 - wall) * (1.0 - wall));
                return half4(lerp(ground, side, onWall) * (half)_State.z, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
