// Gotas sobre el parabrisas visto desde la cabina: gotas quietas que aparecen y se van, y otras que corren hacia
// arriba con la velocidad. Se dibuja solo brillo y borde (sin copiar la pantalla), arriba del tablero.
Shader "HotLaps/Windshield"
{
    Properties
    {
        _Amount ("Lluvia", Range(0, 1)) = 0.5
        _Aspect ("Ancho / alto", Float) = 1.777
        _Speed ("Velocidad (m/s)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _Amount, _Aspect, _Speed;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vertex(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            float2 Hash22(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy);
            }

            // Una capa de gotas en una grilla: devuelve (opacidad, brillo)
            float2 Drops(float2 p, float cells, float life, float run)
            {
                p *= cells;
                p.y -= _Time.y * run;
                float2 id = floor(p);
                float2 random = Hash22(id);
                float2 local = frac(p) - 0.5 - (random - 0.5) * 0.6;
                float age = frac(_Time.y / life + random.x);
                float exists = step(random.y, 0.15 + 0.45 * _Amount);
                float radius = 0.1 + 0.16 * Hash22(id + 17.3).x;
                float d = length(local) / radius;
                float body = smoothstep(1.0, 0.75, d) * exists * (1.0 - age);
                float shine = smoothstep(0.45, 0.0, length(local / radius - float2(-0.3, 0.35))) * body;
                float rim = smoothstep(0.55, 0.95, d) * body;
                return float2(rim * 0.5 + body * 0.12, shine);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float2 p = float2(i.uv.x * _Aspect, i.uv.y);
                float fast = saturate((_Speed - 12.0) / 30.0);
                float2 a = Drops(p, 22.0, 3.5, 0.0);
                float2 b = Drops(p + 3.7, 38.0, 2.2, 0.0);
                float2 c = Drops(float2(p.x, p.y * 0.55) + 7.1, 28.0, 1.4, 6.0) * fast;   // corren hacia arriba
                float2 d = a + b + c;
                float mask = smoothstep(0.42, 0.56, i.uv.y);   // debajo está el tablero
                float alpha = saturate(d.x + d.y * 0.7) * mask * 0.55;
                half3 color = lerp(half3(0.25, 0.28, 0.32), half3(0.95, 0.97, 1.0), saturate(d.y * 2.0 + 0.25));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
