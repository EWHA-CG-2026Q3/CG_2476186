// 과제 5: Toon + Outline + VertexColor를 Pass 2개, 재질 칸 1개로 합친 셰이더
//  Pass 1 (UniversalForward): 정점 색 × Toon 단계 조명 → 면을 칠함
//  Pass 2 (SRPDefaultUnlit) : 법선 방향으로 부풀린 뒷면 → 외곽선
// URP는 오브젝트 하나를 그릴 때 이 두 LightMode의 Pass를 차례로 모두 그려 줌
Shader "CG/S23_ToonOutline"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade Color", Color) = (0.35, 0.35, 0.5, 1)
        _Steps ("Toon Steps", Range(1, 5)) = 3
        _OutlineColor ("Outline Color", Color) = (0.05, 0.04, 0.08, 1)
        _OutlineWidth ("Outline Width", Range(0, 0.1)) = 0.03
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        // 두 Pass가 같은 재질 값을 함께 씀 (재질 칸 1개)
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadeColor;
            float _Steps;
            half4 _OutlineColor;
            float _OutlineWidth;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ToonVertexColor"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; half4 color : COLOR; };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                Light light = GetMainLight();
                float ndl = saturate(dot(normalize(IN.normalWS), light.direction));
                float band = ceil(ndl * _Steps) / _Steps;
                half3 toon = lerp(_ShadeColor.rgb, half3(1, 1, 1), band);
                return half4(toon * IN.color.rgb * _BaseColor.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                float3 pos = IN.positionOS.xyz + normalize(IN.normalOS) * _OutlineWidth;
                OUT.positionCS = TransformObjectToHClip(pos);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
