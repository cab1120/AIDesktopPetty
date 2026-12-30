Shader "SakuramachiTown/Crowd"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Visibility("Visibility", Range(0,1)) = 1
        _Portrait("Face and skin fill", Range(0,1)) = 0
        _Hair("Hair sheen", Range(0,1)) = 0
        _SkinWarmth("Skin warmth", Range(0,1)) = 0.8
        _ClothChroma("Fabric saturation", Range(0.8,1.6)) = 1.32
        _ShadeFill("Shadow fill", Range(0,1)) = 0.78
        [ToggleUI] _AlphaClip("Alpha clip", Float) = 0
        _Cutoff("Alpha threshold", Range(0,1)) = 0.32
        [HideInInspector] _Surface("Transparent", Float) = 0
        [HideInInspector] _Cull("Culling", Float) = 0
        [HideInInspector] _ZWrite("Depth write", Float) = 1
        [HideInInspector] _SrcBlend("Source", Float) = 1
        [HideInInspector] _DstBlend("Destination", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor;
            float _Visibility, _Portrait, _Hair, _AlphaClip, _Cutoff;
            float _SkinWarmth, _ClothChroma, _ShadeFill;
            float _Surface, _Cull, _ZWrite, _SrcBlend, _DstBlend;
        CBUFFER_END
        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        float4 _TownBypass;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float2 uv : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
            half fog : TEXCOORD3;
        };

        Varyings CrowdVertex(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fog = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        // The same pixel mask covers every clothing layer, depth and normal pass.
        // A fixed frame index also keeps a stationary shadow from shimmering.
        half4 CrowdSample(Varyings input)
        {
            half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
            if (_AlphaClip > 0.5) clip(texel.a - _Cutoff);
            if (_Visibility < 1.0)
            {
                float n = InterleavedGradientNoise(floor(input.positionCS.xy), 0);
                clip(_Visibility - (0.001 + 0.998 * n));
            }
            return texel;
        }

        half4 CrowdDepth(Varyings input) : SV_Target
        {
            CrowdSample(input);
            return 0;
        }
        ENDHLSL

        Pass
        {
            Name "CrowdForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CrowdVertex
            #pragma fragment CrowdForward
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog

            half4 CrowdForward(Varyings input, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 base = CrowdSample(input);
                half3 n = NormalizeNormalPerPixel(input.normalWS) * IS_FRONT_VFACE(front, 1.0h, -1.0h);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS),
                                         input.positionWS, half4(1,1,1,1));

                // Match the town's cool shade and warm sunlight. Preserve the painted
                // eye and mouth details when the face turns away from the light.
                half facing = dot(n, sun.direction);
                half band = lerp(smoothstep(-0.10h, 0.25h, facing),
                                 smoothstep(0.20h, 0.65h, facing), 0.45h);
                half lit = band * sun.shadowAttenuation * sun.distanceAttenuation;
                half3 ambient = lerp(saturate(SampleSH(n)), half3(0.65h,0.68h,0.67h), _TownBypass.x);
                // Authored in the town's gamma workflow. Keep weak skylight from
                // multiplying another deep blue shadow into painted albedo.
                half3 shade = lerp(half3(0.70h,0.74h,0.84h), half3(0.96h,0.936h,1.0h), _ShadeFill);
                shade *= 0.975h + 0.06h * ambient + 0.035h * n.y;
                half3 day = clamp(sun.color * half3(1.04h,1.01h,0.97h), 0.75h, 1.12h);
                day = max(day, half3(1.045h,1.0h,0.982h));
                half3 tint = lerp(shade, day, lit);
                half portrait = saturate(_Portrait * 1.8h);
                half3 bounce = lerp(half3(1.0h,0.99h,0.985h),half3(1.09h,0.967h,0.936h),_SkinWarmth);
                tint = lerp(tint, bounce, portrait * (0.86h - 0.24h * lit));

                #if defined(_ADDITIONAL_LIGHTS)
                half3 localLight = 0;
                for (uint k = 0; k < (uint)GetAdditionalLightsCount(); ++k)
                {
                    Light lamp = GetAdditionalLight(k, input.positionWS);
                    half wrap = saturate(dot(n, lamp.direction) * 0.62h + 0.38h);
                    localLight += lamp.color * (wrap * min(0.20, lamp.distanceAttenuation * 0.52));
                }
                tint += min(localLight, half3(0.20h,0.18h,0.16h));
                #endif

                half edge = 1.0h - saturate(dot(n, view));
                half glint = edge * edge * (0.018h + 0.066h * _Hair);
                half value = dot(base.rgb, half3(0.2126h,0.7152h,0.0722h));
                half chroma = lerp(_ClothChroma, 1.12h, max(portrait,_Hair));
                half3 paint = max(0.0h, lerp(value.xxx, base.rgb, chroma));
                paint += paint * (1.0h - saturate(paint)) * lerp(0.15h,0.25h,portrait);
                half3 color = paint * tint + day * glint * (0.2h + 0.8h * lit);
                // Roll off highlights on white uniforms while retaining hue.
                half peak = max(max(color.r,color.g),color.b);
                color *= (1.0h + 0.22h * max(0.0h,peak - 1.0h)) / max(1.0h,peak);
                return half4(MixFog(color, input.fog), _Surface > 0.5 ? saturate(base.a) : 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CrowdShadowVertex
            #pragma fragment CrowdDepth
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings CrowdShadowVertex(Attributes input)
            {
                Varyings output = CrowdVertex(input);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDir = normalize(_LightPosition - output.positionWS);
                #else
                float3 lightDir = _LightDirection;
                #endif
                float4 p = TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, lightDir));
                #if UNITY_REVERSED_Z
                p.z = min(p.z, p.w * UNITY_NEAR_CLIP_VALUE);
                #else
                p.z = max(p.z, p.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = p;
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CrowdVertex
            #pragma fragment CrowdDepth
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CrowdVertex
            #pragma fragment CrowdNormals
            half4 CrowdNormals(Varyings input, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                CrowdSample(input);
                half3 n = NormalizeNormalPerPixel(input.normalWS) * IS_FRONT_VFACE(front, 1.0h, -1.0h);
                return half4(n, 0.0h);
            }
            ENDHLSL
        }
    }
}
