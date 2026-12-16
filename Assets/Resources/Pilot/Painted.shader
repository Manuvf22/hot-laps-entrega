// Pintado del piloto (bloque F): URP Lit con el color decidido en el shader.
// _Mode 0 = buzo: máscara R/G/B (principal, secundario, detalle) y sombreado en A (·2).
// _Mode 1 = casco: diseño por posición en el espacio del casco. _Mode 2 = casco réplica: su textura original.
// _Visor >= 0 pinta la visera por posición en los cascos que no la traen como material aparte.
Shader "HotLaps/Painted"
{
    Properties
    {
        _BaseMap ("Textura", 2D) = "white" {}
        _MaskMap ("Máscara", 2D) = "black" {}
        [Normal] _BumpMap ("Costuras (normales)", 2D) = "bump" {}
        _Color0 ("Principal", Color) = (1, 1, 1, 1)
        _Color1 ("Secundario", Color) = (0, 0, 0, 1)
        _Color2 ("Detalle", Color) = (1, 0, 0, 1)
        _Mode ("Modo", Float) = 0
        _Design ("Diseño", Float) = 0
        _Visor ("Visera", Float) = -1
        _HalfSize ("Semimedidas del casco (m)", Vector) = (0.135, 0.15, 0.185, 0)
        _Smoothness ("Suavidad", Range(0, 1)) = 0.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Color0, _Color1, _Color2;
                float4 _HalfSize;
                float _Mode, _Design, _Visor;
                half _Smoothness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                float fog : TEXCOORD4;
                float4 tangentWS : TEXCOORD5;   // w = signo de la bitangente
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.positionOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.uv = v.uv;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // Negativo adentro de una estrella de 5 puntas de radio r
            float Star(float2 p, float r)
            {
                float angle = atan2(p.x, p.y);
                float slice = 6.2831853 / 5.0;
                float a = abs(frac(angle / slice + 0.5) - 0.5) * slice;
                float2 q = length(p) * float2(cos(a), sin(a));
                float2 tip = float2(r, 0), valley = 0.45 * r * float2(cos(slice * 0.5), sin(slice * 0.5));
                float2 e = valley - tip, w = q - tip;
                return e.x * w.y - e.y * w.x > 0 ? -1 : 1;
            }

            half3 Design(float3 q)
            {
                half3 c = _Color0.rgb;
                if (_Design > 3.5)          // retro de los 80: franjas inclinadas
                {
                    float s = q.y + 0.35 * q.z;
                    if (s > 0.02 && s < 0.16) c = _Color1.rgb;
                    else if (s > 0.22 && s < 0.31) c = _Color2.rgb;
                    else if (s > -0.20 && s < -0.07) c = _Color2.rgb;
                }
                else if (_Design > 2.5)     // estrellas alrededor del casco
                {
                    float2 uv = float2(atan2(q.x, q.z) / 6.2831853 * 9.0, q.y * 2.6);
                    uv.x += 0.5 * floor(uv.y);
                    float2 cell = frac(uv) - 0.5;
                    if (q.y > -0.4 && Star(cell, 0.34) < 0) c = _Color1.rgb;
                    if (q.y < -0.45) c = _Color2.rgb;
                }
                else if (_Design > 1.5)     // dos tonos
                {
                    float h = q.y - 0.25 * q.z + 0.05;
                    if (h < 0) c = _Color1.rgb;
                    if (abs(h) < 0.06) c = _Color2.rgb;
                }
                else if (_Design > 0.5)     // franja central
                {
                    float d = abs(q.x);
                    if (d < 0.24) c = _Color2.rgb;
                    if (d < 0.17) c = _Color1.rgb;
                }
                return c;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half3 albedo = base;
                half metallic = 0, smoothness = _Smoothness;
                float3 q = i.positionOS / _HalfSize.xyz;
                if (_Mode < 0.5)
                {
                    half4 m = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv);
                    half total = saturate(m.r + m.g + m.b);
                    half3 tint = m.r * _Color0.rgb + m.g * _Color1.rgb + m.b * _Color2.rgb;
                    albedo = lerp(base, tint * (m.a * 2), total);
                }
                else if (_Mode < 1.5) albedo = Design(q);
                if (_Visor > -0.5 && q.z > 0.35 && q.y > -0.14 && q.y < 0.3)
                {
                    bool dark = _Visor > 0.5;
                    albedo = dark ? half3(0.03, 0.035, 0.05) : half3(0.3, 0.42, 0.55);
                    metallic = dark ? 0.9 : 0.4;
                    smoothness = 0.95;
                }

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                float3 n = normalize(i.normalWS);
                half3 bump = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv));
                float3 bitangent = i.tangentWS.w * cross(n, i.tangentWS.xyz);
                input.normalWS = dot(i.tangentWS.xyz, i.tangentWS.xyz) < 0.01 ? n
                    : normalize(bump.x * i.tangentWS.xyz + bump.y * bitangent + bump.z * n);
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fog;
                input.bakedGI = SampleSH(input.normalWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = metallic;
                surface.smoothness = smoothness;
                surface.occlusion = 1;
                surface.alpha = 1;
                half4 color = UniversalFragmentPBR(input, surface);
                color.rgb = MixFog(color.rgb, i.fog);
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
