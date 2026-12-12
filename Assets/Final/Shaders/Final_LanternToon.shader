// [기말] ⑤ 조명 2: 비단 초롱 툰 (청사초롱의 비단 면)
// 바탕: S23_Toon (band = ceil(N·L × Steps) / Steps, 그림자색→흰색을 lerp, 주 광원 하나, 단계 수는 고정값)
// 바꾸고 더한 계산
//   1) Half Lambert: N·L 대신 (N·L) × 0.5 + 0.5 로 어두운 면도 부드럽게 밝힘
//   2) 단계 수를 계산으로 정함: 그 점에 들어오는 빛의 세기(밝기)가 셀수록 단계가 많아짐
//      steps = round(lerp(MinSteps, MaxSteps, saturate(빛의 밝기 / BrightLight)))
//      → 초롱 속 불빛 가까이는 결이 곱게, 달빛만 받는 곳은 굵은 단계로 칠해짐
//   3) 밝은 면과 어두운 면에 다른 색: 밝은 면은 따뜻한 색(LitTint), 어두운 면은 쪽빛(ShadeColor)
//   4) 투과광: 초롱 안쪽의 불빛이 비단을 뚫고 나오는 빛. 광원이 면의 뒤쪽에 있을수록(N·L < 0) 밝음
//      transmit = saturate(-N·L)^2 × 감쇠 × Transmission × 비단 색
Shader "CG/Final_LanternToon"
{
    Properties
    {
        _BaseColor ("Base Color (비단 색)", Color) = (0.15, 0.3, 0.75, 1)
        _LitTint ("Lit Tint (밝은 면)", Color) = (1, 0.92, 0.78, 1)
        _ShadeColor ("Shade Color (어두운 면)", Color) = (0.18, 0.2, 0.42, 1)
        _MinSteps ("Min Steps", Range(1, 8)) = 2
        _MaxSteps ("Max Steps", Range(1, 12)) = 6
        _BrightLight ("Bright Light (단계가 가장 많아지는 밝기)", Range(0.05, 4)) = 1
        _Transmission ("Transmission (투과)", Range(0, 4)) = 1.4
        _Ambient ("Ambient", Range(0, 1)) = 0.08
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "LanternToon"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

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
                half4 _BaseColor;
                half4 _LitTint;
                half4 _ShadeColor;
                float _MinSteps;
                float _MaxSteps;
                float _BrightLight;
                float _Transmission;
                float _Ambient;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            // 광원 하나가 이 점에 주는 것을 모음
            //   energy: Half Lambert × 감쇠 × 빛의 밝기 (단계 수와 밝기 단계를 정함)
            //   lightColor: 빛의 색을 같은 세기만큼 더함 (들어온 빛의 평균 색)
            //   transmit: 면 뒤쪽(초롱 안)에서 오는 빛이 비단을 뚫고 나오는 양
            void Gather(Light light, float3 N, inout float energy, inout float3 lightColor, inout float3 transmit)
            {
                // 초롱 속 불빛은 면에서 13 cm밖에 안 떨어져 1/d² 감쇠가 수십 배가 됨 → 1.5까지만
                float near = min(light.distanceAttenuation, 1.5);
                float atten = near * light.shadowAttenuation;
                float ndl = dot(N, light.direction);
                float halfLambert = ndl * 0.5 + 0.5;                      // -1~1 → 0~1
                float strength = halfLambert * halfLambert * atten;        // Valve식 Half Lambert (제곱)
                float lum = dot(light.color, float3(0.299, 0.587, 0.114));
                energy += strength * lum;
                lightColor += light.color * strength;
                float back = saturate(-ndl);                               // 광원이 면 뒤쪽(초롱 안)일수록 1
                transmit += light.color * back * back * near * _Transmission;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 N = normalize(IN.normalWS);
                float energy = 0;
                float3 lightColor = 0;
                float3 transmit = 0;

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                Gather(mainLight, N, energy, lightColor, transmit);

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light light = GetAdditionalLight(lightIndex, IN.positionWS);
                    Gather(light, N, energy, lightColor, transmit);
                LIGHT_LOOP_END

                // 단계 수를 빛의 세기로 정함
                float steps = round(lerp(_MinSteps, _MaxSteps, saturate(energy / _BrightLight)));
                steps = max(steps, 1.0);
                float level = saturate(energy / _BrightLight);
                float band = ceil(level * steps) / steps;                  // 0~1 밝기를 steps 단계로 끊음

                // 어두운 면 = 쪽빛, 밝은 면 = 따뜻한 색, 그 사이를 단계별로
                float3 tone = lerp(_ShadeColor.rgb, _LitTint.rgb, band);
                float3 hue = lightColor / max(energy, 1e-4);               // 들어온 빛들의 평균 색(밝기 1 기준)
                hue = lerp(1.0, saturate(hue), 0.5);
                float3 color = _BaseColor.rgb * (_Ambient + tone * hue * max(band, 0.25));
                color += _BaseColor.rgb * transmit;                        // 비단을 뚫고 나오는 불빛
                return half4(color, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
