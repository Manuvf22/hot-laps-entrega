Shader "HotLaps/TailLamp"
{
    // Lente trasera: plástico de color con prismas, reflejo y emisión con la forma exacta de la malla.
    // La marcha atrás es una caja en el espacio del auto, en valor absoluto de x.
    Properties
    {
        _BaseColor ("Color", Color) = (0.35, 0.01, 0.01, 1)
        _Glow ("Rojo: posición o freno", Float) = 0
        _Reverse ("Marcha atrás", Float) = 0
        _ReverseMin ("Caja atrás, mínimo", Vector) = (9, 9, 0, 0)
        _ReverseMax ("Caja atrás, máximo", Vector) = (9, 9, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4x4 _ToCar;
            float4 _BaseColor, _ReverseMin, _ReverseMax;
            float _Glow, _Reverse;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 car : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.car = mul(_ToCar, float4(input.positionOS.xyz, 1)).xyz;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                float3 v = normalize(GetCameraPositionWS() - i.positionWS);
                // Prismas de 12 mm: cambian apenas la normal y el brillo
                float2 cell = frac(float2(i.car.x + i.car.z, i.car.y) / 0.012) - 0.5;
                float prism = 1.0 - dot(cell, cell) * 1.6;
                float3 bent = normalize(n + float3(cell.x, cell.y, 0) * 0.35);

                float2 p = float2(abs(i.car.x), i.car.y);
                bool reverse = all(p > _ReverseMin.xy) && all(p < _ReverseMax.xy);
                float3 tint = reverse ? float3(0.55, 0.56, 0.58) : _BaseColor.rgb;

                Light sun = GetMainLight();
                float3 color = tint * (SampleSH(n) + sun.color * saturate(dot(bent, sun.direction)) * 0.8) * (0.7 + 0.3 * prism);
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                float fresnel = 0.05 + 0.95 * pow(1.0 - saturate(dot(v, n)), 5.0);
                color += GlossyEnvironmentReflection(reflect(-v, bent), i.positionWS, 0.05, 1.0, screen) * fresnel;
                color += sun.color * pow(saturate(dot(reflect(-v, bent), sun.direction)), 200.0) * 1.5;

                if (reverse) color += float3(1.0, 0.96, 0.9) * _Reverse * 2.5 * prism;
                else color += float3(1.0, 0.035, 0.01) * _Glow * (0.55 + 0.45 * prism);
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
