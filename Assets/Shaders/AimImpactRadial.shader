Shader "Custom/AimImpactRadial"
{
    Properties
    {
        _Color ("Color", Color) = (0.66, 0.97, 0.67, 0.22)
        _Emission ("Emission", Range(0, 4)) = 0.7
        _CenterBoost ("Center Boost", Range(0, 2)) = 0.75
        _EdgeSoftness ("Edge Softness", Range(0.001, 1)) = 0.2
        _RimColor ("Rim Color", Color) = (0.85, 1, 0.86, 0.75)
        _RimWidth ("Rim Width", Range(0.001, 0.5)) = 0.08
        _RimIntensity ("Rim Intensity", Range(0, 4)) = 1.6
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+100" "RenderType" = "Transparent" }
        LOD 100

        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
            };

            float4 _Color;
            float _Emission;
            float _CenterBoost;
            float _EdgeSoftness;
            float4 _RimColor;
            float _RimWidth;
            float _RimIntensity;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 centeredUv = (i.uv - 0.5) * 2.0;
                float radialDistance = length(centeredUv);

                if (radialDistance > 1.0)
                {
                    discard;
                }

                float edgeFade = 1.0 - smoothstep(1.0 - _EdgeSoftness, 1.0, radialDistance);
                float centerGlow = 1.0 - smoothstep(0.0, 1.0, radialDistance);
                float rimMask = smoothstep(1.0 - _RimWidth, 1.0, radialDistance) * edgeFade;

                fixed4 col = _Color;
                col.rgb *= _Emission + centerGlow * _CenterBoost;
                col.a *= saturate(edgeFade + centerGlow * 0.2);
                col.rgb = lerp(col.rgb, _RimColor.rgb * _RimIntensity, rimMask);
                col.a = max(col.a, _RimColor.a * rimMask);
                return col;
            }
            ENDCG
        }
    }
}
