Shader "HotLaps/Headlamp"
{
    // Óptica de faro en un disco: reflector parabólico cromado, bombita y lente estriada, todo calculado en el
    // píxel (no hace falta geometría detrás). Las posiciones van en el espacio del auto con las tapas cerradas.
    Properties
    {
        _Normal ("Normal del disco", Vector) = (0, 0, 1, 0)
        _Glow ("Encendido", Float) = 0
        _LightColor ("Color de la lámpara", Color) = (1, 0.76, 0.54, 1)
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

            float4x4 _ToCar, _FromCar;   // objeto del renderer ↔ espacio del auto (constantes, pose cerrada)
            float4 _Lamps[4];            // xyz centro (m), w radio (m); radio 0 = no hay
            float4 _Normal;
            float _Glow;
            float4 _LightColor;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 lamp : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 camera : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.lamp = mul(_ToCar, float4(input.positionOS.xyz, 1)).xyz;
                o.camera = mul(_ToCar, float4(TransformWorldToObject(GetCameraPositionWS()), 1)).xyz;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float3 LampToWorld(float3 v) { return normalize(TransformObjectToWorldDir(mul((float3x3)_FromCar, v), false)); }

            half4 frag(Varyings i) : SV_Target
            {
                float best = 1e9; float4 lamp = _Lamps[0];
                for (int k = 0; k < 4; k++)
                {
                    float d = distance(i.lamp, _Lamps[k].xyz);
                    if (_Lamps[k].w > 0 && d < best) { best = d; lamp = _Lamps[k]; }
                }
                float3 n = normalize(_Normal.xyz * float3(lamp.x < 0 ? -1 : 1, 1, 1));
                float3 right = normalize(cross(float3(0, 1, 0), n));
                float3 up = cross(n, right);
                float3 d3 = i.lamp - lamp.xyz;
                float2 uv = float2(dot(d3, right), dot(d3, up)) / lamp.w;
                float r = length(uv);
                float3 v = normalize(i.camera - i.lamp);
                float facing = max(abs(dot(v, n)), 0.2);

                // Lente estriada: las estrías verticales desvían la vista (refracción falsa)
                float flute = sin(uv.x * 20.0);
                float2 seen = uv + float2(flute * 0.05, 0) - float2(dot(v, right), dot(v, up)) / facing * 0.3;

                // Reflector: normal de un paraboloide, inclinada hacia el eje, con anillos facetados
                float2 s = clamp(seen, -1, 1);
                float ring = 1.0 + 0.12 * sin(length(s) * 26.0);
                float3 dish = normalize(n - (right * s.x + up * s.y) * 0.9 * ring);
                float3 reflected = reflect(-LampToWorld(v), LampToWorld(dish));
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 color = GlossyEnvironmentReflection(reflected, i.positionWS, 0.08, 1.0, screen) * float3(0.9, 0.92, 0.95);
                color *= 0.55 + 0.45 * smoothstep(0.1, 0.9, length(seen));   // el fondo del cuenco queda más oscuro

                // Bombita: casquillo metálico, vidrio y filamento
                float bulb = length(seen);
                color = lerp(color, float3(0.12, 0.12, 0.13), smoothstep(0.24, 0.20, bulb));
                color = lerp(color, float3(0.45, 0.47, 0.5), smoothstep(0.13, 0.09, bulb));
                color += _LightColor.rgb * _Glow * (7.0 * exp(-bulb * bulb * 18.0) + 1.3 * saturate(1.0 - r) + 0.25 * abs(flute));

                // Vidrio de adelante: brillo rasante, reflejo del cielo y del sol
                float3 glass = normalize(n + right * flute * 0.12);
                float3 glassWS = LampToWorld(glass);
                float3 viewWS = LampToWorld(v);
                float fresnel = 0.04 + 0.96 * pow(1.0 - saturate(dot(viewWS, glassWS)), 5.0);
                float3 mirror = reflect(-viewWS, glassWS);
                color = lerp(color, GlossyEnvironmentReflection(mirror, i.positionWS, 0.02, 1.0, screen), saturate(fresnel));
                Light sun = GetMainLight();
                color += sun.color * pow(saturate(dot(mirror, sun.direction)), 300.0) * 3.0;

                // Aro del portaóptica
                color = lerp(color, color * 0.25, smoothstep(0.88, 0.96, r));
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
