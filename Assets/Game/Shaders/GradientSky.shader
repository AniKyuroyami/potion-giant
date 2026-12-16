Shader "PotionGiant/GradientSky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.30, 0.52, 0.92, 1)
        _HorizonColor ("Horizon", Color) = (0.62, 0.78, 0.93, 1)
        _BottomColor ("Bottom", Color) = (0.50, 0.66, 0.82, 1)
        _Exponent ("Gradient exponent", Range(0.2, 4)) = 0.75
        _SunColor ("Sun colour", Color) = (1, 0.95, 0.80, 1)
        _SunSize ("Sun radius (degrees)", Range(0, 10)) = 3.2
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                half4 _SunColor;
                half _Exponent;
                half _SunSize;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 col;
                if (d.y >= 0.0)
                    col = lerp(_HorizonColor.rgb, _TopColor.rgb, pow(saturate(d.y), _Exponent));
                else
                    col = lerp(_HorizonColor.rgb, _BottomColor.rgb, saturate(-d.y * 4.0));

                // Sun disc and glow, fading out by themselves when the weather dims the sun.
                float3 l = normalize(_MainLightPosition.xyz);
                float sd = dot(d, l);
                half sunPower = saturate(dot(_MainLightColor.rgb, half3(0.3, 0.59, 0.11)) - 0.6) * 1.8;
                float edge = cos(radians(_SunSize));
                half disc = smoothstep(edge - 0.0006, edge + 0.0002, sd);
                half glow = pow(saturate(sd), 64.0) * 0.45 + pow(saturate(sd), 8.0) * 0.10;
                col += _SunColor.rgb * (disc * 1.6 + glow) * sunPower;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
