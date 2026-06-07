Shader "ProjectVOID/HitRevealOutline"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (1, 0, 0, 1)
        _OutlineWidth ("Outline Width", Range(0, 0.25)) = 0.065
        _OutlineBrightness ("Outline Brightness", Range(0, 8)) = 2.25
        _BrightHaloWidth ("Bright Halo Width", Range(0, 0.35)) = 0.04
        _BrightHaloAlpha ("Bright Halo Alpha", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Overlay"
        }

        Pass
        {
            Name "BrightHalo"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ZWrite Off
            ZTest LEqual
            Cull Front
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex BrightHaloVertex
            #pragma fragment BrightHaloFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _OutlineBrightness;
                float _BrightHaloWidth;
                float _BrightHaloAlpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings BrightHaloVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 normalOS = input.normalOS;
                float normalLengthSq = max(dot(normalOS, normalOS), 0.000001);
                normalOS *= rsqrt(normalLengthSq);

                float3 positionOS = input.positionOS.xyz + normalOS * (_OutlineWidth + _BrightHaloWidth);
                output.positionCS = TransformObjectToHClip(positionOS);
                return output;
            }

            half4 BrightHaloFragment(Varyings input) : SV_Target
            {
                half3 brightColor = _OutlineColor.rgb * _OutlineBrightness;
                return half4(brightColor, _OutlineColor.a * _BrightHaloAlpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ZWrite Off
            ZTest LEqual
            Cull Front
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _OutlineBrightness;
                float _BrightHaloWidth;
                float _BrightHaloAlpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings OutlineVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 normalOS = input.normalOS;
                float normalLengthSq = max(dot(normalOS, normalOS), 0.000001);
                normalOS *= rsqrt(normalLengthSq);

                float3 positionOS = input.positionOS.xyz + normalOS * _OutlineWidth;
                output.positionCS = TransformObjectToHClip(positionOS);
                return output;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                half3 brightColor = saturate(_OutlineColor.rgb * _OutlineBrightness);
                return half4(brightColor, _OutlineColor.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
