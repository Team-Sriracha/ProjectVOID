Shader "Custom/FOV/FOVOverlay"
{
    Properties
    {
        _FogColor ("Fog Color", Color) = (0, 0, 0, 0.7)
        _FogIntensity ("Fog Intensity", Range(0, 1)) = 0.7
        _MaskFeatherPixels ("Mask Feather Pixels", Range(0, 4)) = 1.25
        _DepthFeatherTolerance ("Depth Feather Tolerance", Range(0.0001, 0.05)) = 0.006
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Overlay"
            "RenderType" = "Transparent"
        }

        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _FogColor;
            float _FogIntensity;
            float _MaskFeatherPixels;
            float _DepthFeatherTolerance;
            sampler2D _FOVVisibilityMask;
            float4 _FOVVisibilityMask_TexelSize;
            UNITY_DECLARE_DEPTH_TEXTURE(_FOVVisibilityOccluderDepth);

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            // Fullscreen Triangle
            v2f vert (uint vertexID : SV_VertexID)
            {
                v2f o;
                
                float2 uv = float2((vertexID << 1) & 2, vertexID & 2);
                o.vertex = float4(uv * 2.0 - 1.0, 0.0, 1.0);

                #if UNITY_UV_STARTS_AT_TOP
                o.uv = float2(uv.x, 1.0 - uv.y);
                #else
                o.uv = uv;
                #endif
                
                return o;
            }

            float SampleWeightedVisibility(float2 uv, float centerDepth, float weight)
            {
                float visibility = tex2D(_FOVVisibilityMask, uv).r;
                float depth = SAMPLE_DEPTH_TEXTURE(_FOVVisibilityOccluderDepth, uv);
                float depthWeight = saturate(1.0 - abs(depth - centerDepth) / max(_DepthFeatherTolerance, 0.00001));
                return visibility * weight * depthWeight;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 feather = _FOVVisibilityMask_TexelSize.xy * _MaskFeatherPixels;
                float centerDepth = SAMPLE_DEPTH_TEXTURE(_FOVVisibilityOccluderDepth, i.uv);
                float center = tex2D(_FOVVisibilityMask, i.uv).r * 4.0;
                float cross =
                    SampleWeightedVisibility(i.uv + float2(feather.x, 0.0), centerDepth, 2.0) +
                    SampleWeightedVisibility(i.uv - float2(feather.x, 0.0), centerDepth, 2.0) +
                    SampleWeightedVisibility(i.uv + float2(0.0, feather.y), centerDepth, 2.0) +
                    SampleWeightedVisibility(i.uv - float2(0.0, feather.y), centerDepth, 2.0);
                float diagonal =
                    SampleWeightedVisibility(i.uv + feather, centerDepth, 1.0) +
                    SampleWeightedVisibility(i.uv - feather, centerDepth, 1.0) +
                    SampleWeightedVisibility(i.uv + float2(feather.x, -feather.y), centerDepth, 1.0) +
                    SampleWeightedVisibility(i.uv + float2(-feather.x, feather.y), centerDepth, 1.0);
                float visibility = saturate((center + cross + diagonal) * 0.0625);
                fixed4 col = _FogColor;
                col.a *= _FogIntensity * (1.0 - visibility);
                return col;
            }
            ENDCG
        }
    }

    FallBack Off
}
