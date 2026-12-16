Shader "HotLaps/LightStreak"
{
    // Reflejo estirado de una luz sobre el asfalto mojado: mancha gaussiana aditiva.
    Properties { _Color ("Color (HDR)", Color) = (1, 1, 1, 1) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            Offset -1, -1
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Color;
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = i.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float ripple = 0.75 + 0.25 * sin(i.positionWS.x * 31.0) * sin(i.positionWS.z * 27.0);
                return half4(_Color.rgb * exp(-p.x * p.x * 6.0 - p.y * p.y * 3.0) * ripple, 0);
            }
            ENDHLSL
        }
    }
}
