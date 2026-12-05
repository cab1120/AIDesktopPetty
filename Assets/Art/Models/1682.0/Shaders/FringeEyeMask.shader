Shader "PetToon/1682/FringeEyeMask"
{
    Properties
    {
        _FringeMask("Fringe near the eyes", 2D) = "black" {}
        _Cutoff("Mask cutoff", Range(0,1)) = 0.23
        [HideInInspector] _MaskColorWrite("Mask color channels", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Name "Fringe stencil"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZTest LEqual
            Offset -1, -1
            ZWrite Off
            ColorMask [_MaskColorWrite]
            Stencil
            {
                Ref 64
                ReadMask 64
                WriteMask 64
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_FringeMask);
            SAMPLER(sampler_FringeMask);
            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_FringeMask, sampler_FringeMask, input.uv).r - _Cutoff);
                return half4(1, 0, 1, 1);
            }
            ENDHLSL
        }
    }
}
