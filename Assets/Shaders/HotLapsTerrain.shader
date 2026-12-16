// Suelo (E19 y E21): mezcla pasto seco, pasto verde y tierra. La mezcla la guía una foto aérea (Laguna, NAIP) o un
// ruido (circuito propio). De cerca se ven las texturas; de lejos, el color de la foto. Con _Fade = 1 es la franja de
// transición junto al asfalto: la UV2.x es cuánto cubre (1 junto a la pista, 0 afuera) y el borde se recorta con ruido.
Shader "HotLaps/Terrain"
{
    Properties
    {
        _Dry ("Pasto seco", 2D) = "gray" {}
        [Normal] _DryNormal ("Normal pasto seco", 2D) = "bump" {}
        _Green ("Pasto verde", 2D) = "gray" {}
        [Normal] _GreenNormal ("Normal pasto verde", 2D) = "bump" {}
        _Soil ("Tierra", 2D) = "gray" {}
        [Normal] _SoilNormal ("Normal tierra", 2D) = "bump" {}
        _DryTint ("Tono pasto seco", Color) = (1, 1, 1, 1)
        _GreenTint ("Tono pasto verde", Color) = (1, 1, 1, 1)
        _SoilTint ("Tono tierra", Color) = (1, 1, 1, 1)
        _Tile ("Metros de las texturas", Float) = 4
        _Guide ("Foto aérea", 2D) = "gray" {}
        _UseGuide ("Usar foto aérea", Float) = 0
        _GuideRect ("Foto: x0, z0, ancho, alto (m)", Vector) = (0, 0, 1, 1)
        _GuideTint ("Tono de la foto", Color) = (1, 1, 1, 1)
        _Balance ("Mezcla sin foto: seco, tierra", Vector) = (0.3, 0.08, 0, 0)
        _Fade ("Franja de transición", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex GroundVertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "HotLapsGround.hlsl"

            TEXTURE2D(_Dry); SAMPLER(sampler_Dry);
            TEXTURE2D(_DryNormal); TEXTURE2D(_Green); TEXTURE2D(_GreenNormal);
            TEXTURE2D(_Soil); TEXTURE2D(_SoilNormal);
            TEXTURE2D(_Guide); SAMPLER(sampler_Guide);
            float4 _DryTint, _GreenTint, _SoilTint, _GuideRect, _GuideTint, _Balance;
            float _Tile, _UseGuide, _Fade;

            half4 Fragment(Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float wobble = ValueNoise(p / 1.3) * 0.6 + ValueNoise(p / 0.31) * 0.4;
                if (_Fade > 0.5) clip(i.uv2.x - wobble);

                float green, soil;
                float3 photo = 0;
                if (_UseGuide > 0.5)
                {
                    float2 g = (p - _GuideRect.xy) / _GuideRect.zw;
                    photo = SAMPLE_TEXTURE2D(_Guide, sampler_Guide, g).rgb;
                    // Verde donde el verde de la foto supera al rojo; tierra donde es rojiza y sin verde
                    green = smoothstep(-0.02, 0.03, photo.g - photo.r);
                    soil = smoothstep(0.05, 0.12, photo.r - photo.g) * (1.0 - green);
                    photo *= _GuideTint.rgb;
                }
                else
                {
                    float big = ValueNoise(p / 31.0) * 0.7 + ValueNoise(p / 7.0) * 0.3;
                    float dry = smoothstep(1.0 - _Balance.x - 0.1, 1.0 - _Balance.x + 0.1, big);
                    soil = smoothstep(1.0 - _Balance.y - 0.05, 1.0 - _Balance.y + 0.05, ValueNoise(p / 13.0 + 5.0) * 0.8 + 0.2 * wobble);
                    green = 1.0 - dry;
                }
                if (_Fade > 0.5) { soil = max(soil, smoothstep(0.35, 0.75, i.uv2.x)); }

                float2 uv = p / _Tile;
                float2 uv2 = float2(p.y, p.x) / (_Tile * 3.7);   // segunda escala: rompe la repetición
                float3 dryColor = SAMPLE_TEXTURE2D(_Dry, sampler_Dry, uv).rgb * _DryTint.rgb;
                float3 greenColor = SAMPLE_TEXTURE2D(_Green, sampler_Dry, uv).rgb * _GreenTint.rgb;
                float3 soilColor = SAMPLE_TEXTURE2D(_Soil, sampler_Dry, uv).rgb * _SoilTint.rgb;
                float3 albedo = lerp(lerp(dryColor, greenColor, green), soilColor, soil);
                float macro = dot(SAMPLE_TEXTURE2D(_Dry, sampler_Dry, uv2).rgb, 0.333);
                albedo *= 0.75 + 0.6 * macro;

                float3 tn = lerp(lerp(UnpackNormal(SAMPLE_TEXTURE2D(_DryNormal, sampler_Dry, uv)),
                                      UnpackNormal(SAMPLE_TEXTURE2D(_GreenNormal, sampler_Dry, uv)), green),
                                 UnpackNormal(SAMPLE_TEXTURE2D(_SoilNormal, sampler_Dry, uv)), soil);

                if (_UseGuide > 0.5)
                {
                    // Cerca: textura con el brillo de la foto. Lejos (40 → 160 m): el color de la foto.
                    float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                    float luma = dot(photo, float3(0.3, 0.6, 0.1));
                    float3 near = lerp(albedo, albedo * (0.5 + luma) , 0.6);
                    albedo = lerp(near, photo, smoothstep(40.0, 160.0, dist) * 0.85);
                    tn = lerp(tn, float3(0, 0, 1), smoothstep(40.0, 160.0, dist));
                }

                return GroundLit(i, albedo, TopDownNormal(tn, normalize(i.normalWS)), 0.04);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
