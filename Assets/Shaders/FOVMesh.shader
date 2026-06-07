Shader "Custom/FOV/FOVMesh"
{
    Properties
    {
        _DistanceFadeStart ("Distance Fade Start", Range(0.45, 0.95)) = 0.72
        _FalloffExp ("Falloff Exponent", Range(0.1, 5.0)) = 1.8
        _SideFadeWidth ("Side Fade Width", Range(0.05, 0.5)) = 0.42
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
        }

        // Visibility mask는 모든 시야 소스의 밝기를 Max로 합성합니다.
        ColorMask R
        ZWrite Off
        ZTest LEqual
        Cull Off
        Blend One One
        BlendOp Max

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _ViewRadius; // C#에서 전달받음 (최대 시야 거리)
            float _FalloffExp; // C#에서 전달받음 (감쇠 곡선 지수)
            float _DistanceFadeStart;
            float _SideFadeWidth;
            float4 _FOVForwardXZ;
            float _FOVAngle;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 objPos : TEXCOORD1; // Object Space 위치
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.objPos = v.vertex.xyz; // Object Space 위치 저장
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // UV.x: 0(완전 밝음) -> 1(완전 어두움). 여러 시야가 겹치면 RenderTexture에서 Max 합성됩니다.
                float edge01 = saturate(i.uv.x);
                float geomVisibility = 1.0 - smoothstep(0.0, 1.0, edge01);

                // 2. Distance Visibility
                // 시야 끝으로 갈수록 visibility를 줄여 Fog Overlay가 한 번만 자연스럽게 올라오게 합니다.
                float dist = length(i.objPos);
                float radial01 = _ViewRadius > 0 ? saturate(dist / _ViewRadius) : 0;
                float distFade = smoothstep(saturate(_DistanceFadeStart), 1.0, radial01);
                distFade = pow(saturate(distFade), max(_FalloffExp, 0.001)); // 지수 파라미터 적용
                float distanceVisibility = 1.0 - distFade;

                // 부채꼴 좌우 경계는 중심 vertex UV 보간에 의존하지 않고 실제 각도로 계산합니다.
                // 이렇게 해야 원점부터 끝까지 같은 톤으로 부드럽게 어둠에 합쳐집니다.
                float sideVisibility = 1.0;
                if (_FOVAngle < 359.0 && dist > 0.001)
                {
                    float2 dir = normalize(i.objPos.xz);
                    float2 forward = _FOVForwardXZ.xy;
                    float forwardLengthSq = max(dot(forward, forward), 0.0001);
                    forward *= rsqrt(forwardLengthSq);

                    float halfAngle = radians(max(_FOVAngle * 0.5, 0.01));
                    float sideSoftAngle = max(halfAngle * saturate(_SideFadeWidth), radians(0.5));
                    float edgeCos = cos(halfAngle);
                    float clearCos = cos(max(halfAngle - sideSoftAngle, 0.0));
                    float angleDot = dot(dir, forward);
                    sideVisibility = smoothstep(edgeCos, clearCos, angleDot);
                }

                float visibility = saturate(geomVisibility * distanceVisibility * sideVisibility);
                return fixed4(visibility, visibility, visibility, 1.0);
            }
            ENDCG
        }
    }

    FallBack Off
}
