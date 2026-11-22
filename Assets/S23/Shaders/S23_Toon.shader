// S20 Toon 셰이더를 S23 과제용으로 다시 만든 것: 빛의 양(N·L)을 몇 단계로 끊어 칠함
Shader "CG/S23_Toon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade Color", Color) = (0.35, 0.35, 0.5, 1)
        _Steps ("Toon Steps", Range(1, 5)) = 3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Toon"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadeColor;
                float _Steps;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                Light light = GetMainLight();
                float ndl = saturate(dot(normalize(IN.normalWS), light.direction));
                float band = ceil(ndl * _Steps) / _Steps;   // 0~1 빛의 양을 _Steps 단계로 끊기
                half3 col = lerp(_ShadeColor.rgb, half3(1, 1, 1), band) * _BaseColor.rgb;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
