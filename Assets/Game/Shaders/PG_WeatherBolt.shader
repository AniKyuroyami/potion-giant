// A whole lightning bolt with its branches in one mesh and one draw call. The mesh is a set of thin ribbons that this
// shader turns towards the camera: a white-hot core in a wide blue glow, never thinner than a few pixels, so a strike
// out at sea still reads. Additive and not fogged: lightning cuts through rain and mist.
// Mesh (made by WeatherPart): position = unit bolt (y 0 = ground, 1 = clouds), normal = direction of the ribbon,
// uv = (side -1..1, way down 0..1), uv2 = (thickness, random number per branch).
Shader "PotionGiant/WeatherBolt"
{
    Properties
    {
        [HDR] _CoreColor ("Core", Color) = (3.2, 3.4, 3.8, 1)
        [HDR] _GlowColor ("Glow", Color) = (0.55, 0.75, 1.9, 1)
        _Width ("Half width of the ribbon (m)", Float) = 2.6
        _MinAngle ("Smallest half width per metre of distance", Float) = 0.011
        // Driven by WeatherLightning: x = brightness, y = how far down it has grown 0..1, z = seed, w = crackle (m)
        _Bolt ("State", Vector) = (1, 1, 0, 0.5)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+30" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeatherBolt"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, Zero One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _GlowColor;
                float4 _Bolt;
                float _Width;
                float _MinAngle;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;      // side, way down, thickness, random
            };

            float Hash(float n) { return frac(sin(n) * 43758.5453); }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 along = normalize(mul((float3x3)UNITY_MATRIX_M, v.normalOS));

                // Crackle: the whole channel jumps a little every few hundredths of a second. The foot stays put.
                float beat = floor(_Time.y * 28.0) + _Bolt.z * 17.0;
                float id = floor(v.uv.y * 60.0) + v.uv2.y * 91.0;
                float loose = _Bolt.w * saturate((1.0 - v.uv.y) * 6.0);
                p += (float3(Hash(id * 1.7 + beat), Hash(id * 2.9 + beat), Hash(id * 4.3 + beat)) - 0.5) * loose;

                float3 toCamera = GetCameraPositionWS() - p;
                float dist = length(toCamera);
                float3 side = cross(along, toCamera / max(dist, 0.01));
                side /= max(length(side), 0.001);
                float halfWidth = max(_Width, dist * _MinAngle) * v.uv2.x;
                p += side * (v.uv.x * halfWidth);

                o.positionCS = TransformWorldToHClip(p);
                o.uv = float4(v.uv, v.uv2);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half x = abs((half)i.uv.x);
                half core = smoothstep(0.17, 0.07, x);
                half glow = (1.0 - x);
                glow = glow * glow * glow * 0.55;
                half thin = (half)i.uv.z;
                half grown = smoothstep(0.0, 0.05, (half)(_Bolt.y * 1.06 - i.uv.y));     // it comes down, it does not just appear
                half cloud = smoothstep(0.0, 0.10, (half)i.uv.y);                         // fades into the cloud at the top
                half power = (half)_Bolt.x * grown * (0.25 + 0.75 * cloud) * (0.35 + 0.65 * thin);
                return half4((_CoreColor.rgb * core + _GlowColor.rgb * glow) * power, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
