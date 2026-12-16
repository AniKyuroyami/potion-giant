// Dense rain or snow for the price of one draw call: a tube with pointed ends around the camera, its axis along the
// fall direction, with sheets of streaks (or flakes) scrolling down it. It is real geometry a few metres away, so
// walls and roofs closer than that hide it by themselves: it never rains inside a room.
// Texture: R = streak, G = a random number per streak. Less rain means fewer streaks, not fainter ones.
// Mesh (made by WeatherPart): uv = (around 0..1, metres along the axis / radius), color.a = fade towards the tips.
// Globals read: _PgWeatherLight (set by WeatherSystem).
Shader "PotionGiant/WeatherShell"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Sheet", 2D) = "black" {}
        [MainColor] _BaseColor ("Colour", Color) = (0.85, 0.92, 1.0, 0.5)
        _Tiles ("Tiles: around A, along A, around B, along B (around = whole numbers)", Vector) = (7, 0.5, 11, 0.7)
        _Sway ("Sideways sway", Range(0, 0.1)) = 0
        // Driven by WeatherVeil
        _Amount ("Amount", Range(0, 1)) = 1
        _Scroll ("Scroll (A, B), wrapped to 0..1", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+15" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeatherShell"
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
                half4 _BaseColor;
                float4 _Tiles;
                float4 _Scroll;
                half _Sway;
                half _Amount;
            CBUFFER_END

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            half4 _PgWeatherLight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                float2 a = v.uv * _Tiles.xy;
                float2 b = v.uv * _Tiles.zw + float2(0.37, 0.61);
                a.x += sin(v.uv.y * 5.0 + _Time.y * 0.9) * _Sway * _Tiles.x;
                b.x -= sin(v.uv.y * 4.0 + _Time.y * 0.7 + 1.7) * _Sway * _Tiles.z;
                o.uv = float4(a.x, a.y + _Scroll.x, b.x, b.y + _Scroll.y);
                half3 light = _PgWeatherLight.a > 0.0 ? _PgWeatherLight.rgb : half3(1, 1, 1);
                o.color = half4(_BaseColor.rgb * light, _BaseColor.a * v.color.a);
                return o;
            }

            half Sheet(float2 uv, half amount)
            {
                half2 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rg;
                return t.r * smoothstep(t.g - 0.02, t.g + 0.06, amount * 1.1 - 0.04);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half a = Sheet(i.uv.xy, _Amount);
                half b = Sheet(i.uv.zw, _Amount) * 0.7;
                half m = a + b - a * b;
                return half4(i.color.rgb, i.color.a * m);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
