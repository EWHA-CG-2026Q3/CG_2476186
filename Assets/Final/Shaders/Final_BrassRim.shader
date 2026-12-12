// [기말] ⑤ 조명 1: 달빛 림 놋쇠 (혼천의 고리)
// 바탕: S19_MyPhongAbs (Phong: R = reflect(-L, N), spec = (R·V)^n, 주 광원 하나)
// 바꾸고 더한 계산
//   1) 반사광을 Blinn-Phong으로: 반사 벡터 대신 L과 V의 중간 벡터 H = normalize(L + V), spec = (N·H)^n
//      정규화 계수 (n + 8) / 8 을 곱해 하이라이트가 좁아져도 에너지가 줄지 않게 함
//   2) 촛불·초롱 같은 보조 광원(점광원)마다 같은 확산광 + 반사광을 더함 (거리 감쇠 포함)
//   3) 림: 가장자리일수록(N·V가 0에 가까울수록) 달빛 색으로 밝힘. 단, 주 광원을 등진 쪽에만 강하게
//      rim = (1 - N·V)^p × (0.35 + 0.65 × (1 - N·L))  → 어두운 면의 윤곽이 달빛에 떠오름
//   4) 주 광원 그림자를 받음
Shader "CG/Final_BrassRim"
{
    Properties
    {
        _BaseColor ("Base Color (놋쇠)", Color) = (0.78, 0.58, 0.26, 1)
        _Shininess ("Shininess", Range(1, 512)) = 96
        _Ambient ("Ambient", Range(0, 1)) = 0.12
        _RimColor ("Rim Color (달빛)", Color) = (0.55, 0.7, 1, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 4)) = 1.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "BrassRim"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Shininess;
                float _Ambient;
                float4 _RimColor;
                float _RimPower;
                float _RimStrength;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS   = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            // 광원 하나의 확산광 + Blinn-Phong 반사광 (빛의 색, 감쇠까지 곱한 값)
            float3 BlinnPhong(Light light, float3 N, float3 V, float3 albedo)
            {
                float3 L = light.direction;
                float3 H = normalize(L + V);                                   // 중간 벡터
                float atten = light.distanceAttenuation * light.shadowAttenuation;
                float diffuse = saturate(dot(N, L));
                float norm = (_Shininess + 8.0) / 8.0;                         // 에너지 보존 정규화
                float specular = norm * pow(saturate(dot(N, H)), _Shininess) * step(0.0, dot(N, L));
                return (albedo * diffuse + albedo * specular) * light.color * atten;   // 금속: 반사광도 놋쇠 색
            }

            float4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                float3 V = normalize(GetCameraPositionWS() - input.positionWS);
                float3 albedo = _BaseColor.rgb;

                // 주 광원(달빛) + 그림자
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 color = albedo * _Ambient + BlinnPhong(mainLight, N, V, albedo);

                // 보조 광원(촛불, 초롱, 자수정 불빛)
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light light = GetAdditionalLight(lightIndex, input.positionWS);
                    color += BlinnPhong(light, N, V, albedo);
                LIGHT_LOOP_END

                // 달빛 림: 가장자리 + 주 광원을 등진 쪽일수록 강하게
                float facing = 1.0 - saturate(dot(N, V));
                float away = 1.0 - saturate(dot(N, mainLight.direction));
                float rim = pow(facing, _RimPower) * (0.35 + 0.65 * away) * _RimStrength;
                color += _RimColor.rgb * rim;

                return float4(color, 1);
            }
            ENDHLSL
        }

        // 그림자를 드리우고(ShadowCaster), 깊이를 씀(DepthOnly: 피사계 심도 등 후처리가 씀)
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
