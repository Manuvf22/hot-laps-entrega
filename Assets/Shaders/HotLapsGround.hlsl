// Parte común de los shaders de piso (asfalto y suelo): texturas mapeadas en el mundo (x, z) e iluminación PBR de URP.
#ifndef HOTLAPS_GROUND_INCLUDED
#define HOTLAPS_GROUND_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float2 uv2 : TEXCOORD2;
    float fog : TEXCOORD3;
    float2 uv : TEXCOORD4;
};

Varyings GroundVertex(Attributes input)
{
    Varyings o;
    o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    o.uv2 = input.uv2;
    o.uv = input.uv;
    o.fog = ComputeFogFactor(o.positionCS.z);
    return o;
}

// Ruido de valor 2D (0..1) para mezclas, parches y bordes.
float Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float ValueNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Normal de una textura mapeada desde arriba (tangente = X, bitangente = Z) sumada a la normal de la malla.
float3 TopDownNormal(float3 tn, float3 n)
{
    return normalize(float3(tn.x + n.x, n.y, tn.y + n.z));
}

half4 GroundLit(Varyings i, float3 albedo, float3 normalWS, float smoothness)
{
    InputData data = (InputData)0;
    data.positionWS = i.positionWS;
    data.normalWS = normalWS;
    data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
    data.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
    data.fogCoord = i.fog;
    data.bakedGI = SampleSH(normalWS);
    data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
    data.shadowMask = half4(1, 1, 1, 1);

    SurfaceData surface = (SurfaceData)0;
    surface.albedo = albedo;
    surface.smoothness = smoothness;
    surface.occlusion = 1;
    surface.alpha = 1;

    half4 color = UniversalFragmentPBR(data, surface);
    color.rgb = MixFog(color.rgb, i.fog);
    color.a = 1;
    return color;
}

#endif
