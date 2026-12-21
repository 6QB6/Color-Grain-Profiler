Shader "ColorGrain/Search"
{
    Properties
    {
        [HideInInspector] _BackgroundRgb ("Background RGB (linear)", Vector) = (0.2, 0.2, 0.2, 1)
        [HideInInspector] _Mode ("Panel mode", Float) = 0
        [HideInInspector] _ZTest ("Depth test", Float) = 4
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Search"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            // The disc layer is drawn after the background without a depth test, so the two
            // coplanar layers never depend on depth precision.
            ZTest [_ZTest]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BackgroundRgb;
                float _Mode;
                float _ZTest;
                float _ZWrite;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                // Offset from the disc center in degrees of visual angle.
                float2 uv : TEXCOORD0;
                // Linear RGB and visibility of the disc.
                float4 color : TEXCOORD1;
                // Disc radius and outline width in degrees. A negative radius marks the background.
                float4 shape : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : TEXCOORD1;
                float4 shape : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                output.shape = input.shape;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Mode < 0.5)
                    return float4(0.012, 0.012, 0.012, 1.0);

                float3 background = _BackgroundRgb.rgb;
                if (input.shape.x < 0.0)
                    return float4(background, 1.0);

                float radius = length(input.uv);
                float pixel = max(fwidth(radius), 0.000001);
                // Difference of the two edge coverages integrates the narrow outline over a pixel.
                float diskCoverage = saturate((input.shape.x - radius) / pixel + 0.5);
                float edgeCoverage = saturate((input.shape.x + input.shape.y - radius) / pixel + 0.5);
                float3 disc = background * (1.0 - edgeCoverage) + input.color.rgb * diskCoverage;
                return float4(lerp(background, disc, saturate(input.color.a)), 1.0);
            }
            ENDHLSL
        }
    }
}
