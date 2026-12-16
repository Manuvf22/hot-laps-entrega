// Asfalto de la pista (E18): dos texturas mezcladas con ruido para que no se note la repetición, goma sobre la
// trazada de mínima curvatura, marcas de frenada, parches y grietas. La malla trae en la UV2:
// x = distancia lateral (m) a la trazada, y = intensidad de la frenada (0..1).
Shader "HotLaps/Asphalt"
{
    Properties
    {
        _AlbedoA ("Albedo A", 2D) = "gray" {}
        [Normal] _NormalA ("Normal A", 2D) = "bump" {}
        _SmoothA ("Suavidad A (alfa)", 2D) = "black" {}
        _AlbedoB ("Albedo B", 2D) = "gray" {}
        [Normal] _NormalB ("Normal B", 2D) = "bump" {}
        _SmoothB ("Suavidad B (alfa)", 2D) = "black" {}
        _GainA ("Ganancia A (lineal)", Vector) = (1, 1, 1, 1)
        _GainB ("Ganancia B (lineal)", Vector) = (1, 1, 1, 1)
        _TileA ("Metros de la textura A", Float) = 3.5
        _TileB ("Metros de la textura B", Float) = 5.3
        _Rubber ("Goma en la trazada", Range(0, 1)) = 1
        _Wear ("Parches y grietas", Range(0, 1)) = 1
        _MixB ("Parte máxima de la segunda textura", Range(0, 1)) = 1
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

            TEXTURE2D(_AlbedoA); SAMPLER(sampler_AlbedoA);
            TEXTURE2D(_NormalA); TEXTURE2D(_SmoothA);
            TEXTURE2D(_AlbedoB); TEXTURE2D(_NormalB); TEXTURE2D(_SmoothB);
            float4 _GainA, _GainB;
            float _TileA, _TileB, _Rubber, _Wear, _MixB;
            // Agua (RainEffects): mapa de tramos × carriles, el mismo de la física. uv.x = a lo ancho, uv.y = metros / 4
            TEXTURE2D(_HLWaterMap); SAMPLER(sampler_HLWaterMap);
            float _HLWet, _HLRain, _HLTrackLength;

            // Ondas de las gotas en los charcos: anillos que crecen en celdas de 0,35 m
            float2 Ripples(float2 p)
            {
                float2 cell = floor(p / 0.35), f = frac(p / 0.35) - 0.5;
                float phase = frac(_Time.y * 1.6 + Hash21(cell));
                float r = length(f);
                float ring = sin((r - phase * 0.5) * 40.0) * smoothstep(0.08, 0.0, abs(r - phase * 0.5)) * (1.0 - phase);
                return f / max(r, 0.001) * ring;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float2 uvA = p / _TileA;
                float2 uvB = float2(p.y, -p.x) / _TileB;   // girada 90°: la segunda textura no se alinea con la primera
                // Mezcla por manchas de ~10 m con borde irregular
                float mixB = smoothstep(0.35, 0.65, ValueNoise(p / 11.0) * 0.75 + ValueNoise(p / 2.7) * 0.25) * _MixB;

                float3 albedo = lerp(SAMPLE_TEXTURE2D(_AlbedoA, sampler_AlbedoA, uvA).rgb * _GainA.rgb,
                                     SAMPLE_TEXTURE2D(_AlbedoB, sampler_AlbedoA, uvB).rgb * _GainB.rgb, mixB);
                float3 nA = UnpackNormal(SAMPLE_TEXTURE2D(_NormalA, sampler_AlbedoA, uvA));
                float3 nB = UnpackNormal(SAMPLE_TEXTURE2D(_NormalB, sampler_AlbedoA, uvB));
                nB.xy = float2(-nB.y, nB.x);
                float3 tn = lerp(nA, nB, mixB);
                float smoothness = lerp(SAMPLE_TEXTURE2D(_SmoothA, sampler_AlbedoA, uvA).a,
                                        SAMPLE_TEXTURE2D(_SmoothB, sampler_AlbedoA, uvB).a, mixB) * 0.55;
                // Variación de tono a gran escala (~40 m)
                albedo *= 0.9 + 0.2 * ValueNoise(p / 37.0 + 17.0);

                // Parches: rectángulos de asfalto más nuevo o más viejo en algunas celdas de 23 × 17 m
                float2 cell = floor(p / float2(23.0, 17.0));
                float2 local = frac(p / float2(23.0, 17.0));
                float pick = Hash21(cell);
                if (_Wear > 0 && pick > 0.88)
                {
                    float2 lo = 0.15 + 0.3 * float2(Hash21(cell + 3.1), Hash21(cell + 7.7));
                    float2 hi = lo + 0.12 + 0.25 * float2(Hash21(cell + 1.3), Hash21(cell + 5.9));
                    float inside = step(lo.x, local.x) * step(local.x, hi.x) * step(lo.y, local.y) * step(local.y, hi.y);
                    albedo *= lerp(1.0, pick > 0.94 ? 1.22 : 0.74, inside * _Wear);
                }
                // Grietas: líneas donde un ruido cruza 0,5, solo en algunas zonas
                float crackNoise = ValueNoise(p / 1.9) * 0.7 + ValueNoise(p / 0.43) * 0.3;
                float width = fwidth(crackNoise) + 0.006;
                float crack = 1.0 - smoothstep(0.0, width, abs(crackNoise - 0.5));
                crack *= smoothstep(0.66, 0.8, ValueNoise(p / 14.0 + 41.0)) * _Wear * saturate(1.0 - width * 25.0);
                albedo *= 1.0 - 0.55 * crack;

                // Goma sobre la trazada: más oscura y lisa, con borde difuso
                float d = abs(i.uv2.x);
                float rubber = (1.0 - smoothstep(0.4, 2.2, d)) * (0.75 + 0.25 * ValueNoise(p / 3.0)) * _Rubber;
                albedo *= 1.0 - 0.38 * rubber;
                smoothness = lerp(smoothness, max(smoothness, 0.42), rubber);
                // Marcas de frenada: dos rayas a ±0,7 m (la trocha del auto) antes de las curvas fuertes
                float streak = 1.0 - smoothstep(0.07, 0.16, abs(d - 0.7));
                float broken = smoothstep(0.25, 0.6, ValueNoise(p / 6.0 + 9.0));
                albedo *= 1.0 - 0.55 * streak * broken * i.uv2.y * _Rubber;

                // Mojado: más oscuro y liso; donde hay más de media lámina es charco, espejo con ondas
                if (_HLWet > 0.5)
                {
                    float water = SAMPLE_TEXTURE2D(_HLWaterMap, sampler_HLWaterMap,
                        float2(i.uv.y * 4.0 / _HLTrackLength, i.uv.x)).r;
                    water = saturate(water + (ValueNoise(p / 1.7) - 0.5) * 0.25 * saturate(water * 4.0));
                    float wet = saturate(water * 3.5);
                    float puddle = smoothstep(0.42, 0.62, water);
                    albedo *= lerp(1.0, 0.66, wet) * lerp(1.0, 0.8, puddle);
                    smoothness = lerp(smoothness, 0.72 + 0.12 * rubber, wet);
                    smoothness = lerp(smoothness, 0.95, puddle);
                    tn.xy *= lerp(1.0, 0.35, wet) * (1.0 - puddle);
                    tn.xy += Ripples(p) * puddle * _HLRain * 0.35;
                }

                return GroundLit(i, albedo, TopDownNormal(tn, normalize(i.normalWS)), smoothness);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
