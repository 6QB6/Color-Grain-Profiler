Shader "ColorGrain/Stimulus"
{
    Properties
    {
        [HideInInspector] _PanelMetres ("Panel dimensions", Vector) = (1, 1, 0, 0)
        [HideInInspector] _StimulusMetres ("Stimulus radii and outline", Vector) = (0.05, 0.1, 0.001, 0)
        [HideInInspector] _ReferenceRgb ("Reference RGB", Vector) = (0, 0, 0, 1)
        [HideInInspector] _ComparisonRgb ("Comparison RGB", Vector) = (0, 0, 0, 1)
        [HideInInspector] _Grid ("Voronoi grid", Vector) = (30, 18, 0, 0)
        [HideInInspector] _PaletteTexture ("Mosaic palette", 2D) = "white" {}
        [HideInInspector] _PaletteCount ("Active palette entries", Float) = 16
        [HideInInspector] _Seed ("Mosaic seed", Float) = 0
        [HideInInspector] _MosaicSeconds ("Active mosaic time", Float) = 0
        [HideInInspector] _MosaicRate ("Mosaic cycles per second", Float) = 0.045
        [HideInInspector] _MosaicColorRate ("Mosaic color cycles per second", Float) = 0
        [HideInInspector] _Mode ("Panel mode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Stimulus"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PaletteTexture);
            SAMPLER(sampler_PaletteTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _PanelMetres;
                float4 _StimulusMetres;
                float4 _ReferenceRgb;
                float4 _ComparisonRgb;
                float4 _Grid;
                float _PaletteCount;
                float _Seed;
                float _MosaicSeconds;
                float _MosaicRate;
                float _MosaicColorRate;
                float _Mode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            uint HashMosaicCell(uint value)
            {
                value ^= value >> 16;
                value *= 0x7feb352du;
                value ^= value >> 15;
                value *= 0x846ca68bu;
                return value ^ (value >> 16);
            }

            float MosaicUnitInterval(uint value)
            {
                return (value & 0x00ffffffu) / 16777216.0;
            }

            float3 MosaicPaletteColor(uint paletteIndex)
            {
                float2 paletteUv = float2((paletteIndex + 0.5) / _PaletteCount, 0.5);
                return SAMPLE_TEXTURE2D_LOD(_PaletteTexture, sampler_PaletteTexture, paletteUv, 0).rgb;
            }

            float3 Mosaic(float2 uv)
            {
                float2 position = uv * _Grid.xy;
                int2 baseCell = (int2)floor(position);
                float nearest = 10.0;
                float nextNearest = 10.0;
                float2 nearestSite = 0.0;
                float2 nextSite = 0.0;
                uint nearestSeed = 0;
                float timeAngle = 6.283185307 * frac(_MosaicSeconds * _MosaicRate);
                [unroll] for (int y = -1; y <= 1; ++y)
                [unroll] for (int x = -1; x <= 1; ++x)
                {
                    int2 cell = baseCell + int2(x, y);
                    uint seed = HashMosaicCell((uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u ^ (uint)_Seed);
                    float2 phase = 6.283185307 * float2(MosaicUnitInterval(seed), MosaicUnitInterval(HashMosaicCell(seed)));
                    float2 site = (float2)cell + 0.5 + 0.25 * sin(timeAngle + phase);
                    float distanceSquared = dot(position - site, position - site);
                    if (distanceSquared < nearest)
                    {
                        nextNearest = nearest;
                        nextSite = nearestSite;
                        nearest = distanceSquared;
                        nearestSite = site;
                        nearestSeed = seed;
                    }
                    else if (distanceSquared < nextNearest)
                    {
                        nextNearest = distanceSquared;
                        nextSite = site;
                    }
                }

                // The squared distances are equal at the shared edge. Use the
                // local pixel footprint to filter a thin line as the sites move.
                float2 siteDelta = nextSite - nearestSite;
                float2 screenGradient = 2.0 * float2(
                    dot(siteDelta, ddx(position)), dot(siteDelta, ddy(position)));
                float edgePixels = (nextNearest - nearest) / max(length(screenGradient), 0.000001);
                float outline = 0.65 * saturate(1.0 - edgePixels);

                uint count = (uint)_PaletteCount;
                uint first = HashMosaicCell(nearestSeed ^ 0x9e3779b9u) % count;
                float3 baseColor = MosaicPaletteColor(first);
                if (_MosaicColorRate > 0.0 && count >= 2u)
                {
                    uint offset = 1u + HashMosaicCell(nearestSeed ^ 0x85ebca6bu) % (count - 1u);
                    uint second = (first + offset) % count;
                    float phase = MosaicUnitInterval(HashMosaicCell(nearestSeed ^ 0xc2b2ae35u));
                    float angle = 6.283185307 * frac(_MosaicSeconds * _MosaicColorRate + phase);
                    float blend = 0.5 - 0.5 * cos(angle);
                    baseColor = lerp(baseColor, MosaicPaletteColor(second), blend);
                }
                return baseColor * (1.0 - outline);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Mode < 0.5)
                    return float4(0.012, 0.012, 0.012, 1.0);

                float radius = length((input.uv - 0.5) * _PanelMetres.xy);
                float pixel = max(fwidth(radius), 0.000001);
                float inner = _StimulusMetres.x;
                float outer = _StimulusMetres.y;
                float outline = _StimulusMetres.z;
                // Difference of the two edge coverages integrates the narrow outline over a pixel.
                float diskCoverage = saturate((inner - radius) / pixel + 0.5);
                float edgeCoverage = saturate((inner + outline - radius) / pixel + 0.5);
                float outerCoverage = saturate((outer - radius) / pixel + 0.5);
                float3 rest = _Mode < 1.5 ? float3(0.16, 0.16, 0.16) : Mosaic(input.uv);
                float3 comparison = _Mode < 1.5 ? float3(0.8, 0.8, 0.8) : _ComparisonRgb.rgb;
                float3 reference = _Mode < 1.5 ? float3(0.8, 0.8, 0.8) : _ReferenceRgb.rgb;
                return float4(rest * (1.0 - outerCoverage) + reference * (outerCoverage - edgeCoverage)
                    + comparison * diskCoverage, 1.0);
            }
            ENDHLSL
        }
    }
}
