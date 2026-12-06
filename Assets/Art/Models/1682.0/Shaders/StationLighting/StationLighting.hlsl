#ifndef PET_STATION_LIGHTING_INCLUDED
#define PET_STATION_LIGHTING_INCLUDED

#if defined(PET_FACE)
TEXTURE2D(_FaceCelControl);
SAMPLER(sampler_FaceCelControl);
TEXTURE2D(_FaceShadowMap);
SAMPLER(sampler_FaceShadowMap);
float4 _StationHeadForwardWS;
float4 _StationHeadUpWS;
half _FaceMapInfluence;

half StationFaceShade(half3 map, half3 normal, half3 lightDirection, half3 forward, half3 up)
{
    half3 right = SafeNormalize(cross(up, forward));
    half2 horizontal = half2(dot(lightDirection, right), dot(lightDirection, forward));
    half horizontalLength = length(horizontal);
    half angle = atan2(abs(horizontal.x), horizontal.y + 0.001h) * 0.318309886h;
    angle *= smoothstep(0.015h, 0.18h, horizontalLength);

    // Independent directions share the original UV atlas, including its seams.
    // The affected side changes continuously when crossing the front or back.
    half onset = lerp(map.g, map.r, smoothstep(-0.12h, 0.12h, horizontal.x));
    half delta = angle - onset + 0.038h;
    half feather = max(0.036h, fwidth(delta) * 0.65h);
    half directional = smoothstep(-feather, feather, delta);
    half backlight = smoothstep(0.80h, 1.0h, angle);
    directional = max(directional, 0.78h * backlight);

    // Keep a weak connected cheek and chin tone even under frontal light.
    half higher = saturate(dot(lightDirection, up) * 0.5h + 0.5h);
    half form = map.b * lerp(0.37h, 0.59h, higher);
    form = max(form, 0.23h * (1.0h - saturate(dot(normal, lightDirection) * 0.5h + 0.5h)));
    return lerp(form, 1.0h, directional * 0.87h);
}
#endif

half StationCastBand(half attenuation)
{
#if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    half strength = GetMainLightShadowParams().x;
    half occlusion = saturate((1.0h - attenuation) / max(strength, 0.001h));
    // A weak receiver requires deeper occlusion. Below this setting it uses the
    // geometric band only, avoiding small self-shadows on the face.
    half cutoff = lerp(1.12h, 0.57h, _ReceiveShadowStrength);
    return smoothstep(cutoff - 0.018h, cutoff + 0.018h, occlusion);
#else
    return 0.0h;
#endif
}

half3 StationRampSwatch(half u)
{
    // The original Ramp has five night rows followed by five day rows.
    half row = clamp(floor(_RampID + 0.5h), 1.0h, 5.0h);
    half nightV = 0.45h - (row - 1.0h) * 0.1h;
    half3 day = SAMPLE_TEXTURE2D(_RampTex, sampler_RampTex, half2(u, nightV + 0.5h)).rgb;
    half3 night = SAMPLE_TEXTURE2D(_RampTex, sampler_RampTex, half2(u, nightV)).rgb;
    return lerp(day, night, saturate(_DayOrNight));
}


half4 StationFragment(PetVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    half3 normal = SafeNormalize(input.normalWS) * IS_FRONT_VFACE(facing, 1.0h, -1.0h);
    half3 lightingNormal = normal;
    float2 uv = input.uv;
#if defined(PET_BODY)
    uv = lerp(uv, input.backUV, IS_FRONT_VFACE(facing, 0.0h, 1.0h) * _UseUV1Backface);
#endif
    half3 baseColor = _BaseColor.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
#if defined(PET_FACE)
    half3 faceControl = SAMPLE_TEXTURE2D(_FaceCelControl, sampler_FaceCelControl, uv).rgb;
    half3 forward = _StationHeadForwardWS.w > 0.5
        ? SafeNormalize(_StationHeadForwardWS.xyz) : SafeNormalize(TransformObjectToWorldDir(_FaceForwardOS.xyz));
    half3 up = _StationHeadUpWS.w > 0.5 ? SafeNormalize(_StationHeadUpWS.xyz) : half3(0, 1, 0);
    half flatten = smoothstep(min(_FaceFlattenStart, 0.99), 1, dot(normal, forward));
    half3 right = SafeNormalize(cross(up, forward));
    half3 faceNormal = SafeNormalize(forward + right * (faceControl.r * 2.0h - 1.0h));
    half3 outsideFace = SafeNormalize(lerp(normal, forward, flatten * _FaceNormalFlatten));
    lightingNormal = SafeNormalize(lerp(outsideFace, faceNormal, faceControl.b));
#endif

    Light key = GetMainLight();
    float3 shadowReceiver = input.positionWS;
#if defined(STATION_CLOTH)
    // Ignore shallow occlusion from overlapping cloth folds. Moving only the
    // shadow sample towards the sun preserves the cast shadow of larger objects.
    shadowReceiver += key.direction * 0.024;
#endif
    half3 lightDir = SafeNormalize(key.direction);
    half ndotl = dot(lightingNormal, lightDir);
    half halfLambert = ndotl * 0.5h + 0.5h;
    half lightValue = _UseRampShadow > 0.5 ? halfLambert : saturate(ndotl);
#if defined(PET_FACE)
    lightValue += _FaceLightBias;
#endif
#if defined(PET_BODY)
    lightValue += input.vertexBias;
#endif
    lightValue = saturate(lightValue);

    half threshold = _UseRampShadow > 0.5h ? _ShadowPosition : _ShadowThreshold;
    // Limit the blend to rasterization of the edge. Values away from it always
    // select the same palette swatch, even when both shadow tests agree.
    half edge = max(0.001h, min(_ShadowSoftness, fwidth(lightValue) * 0.5h));
    half dark = max(1.0h - smoothstep(threshold - edge, threshold + edge, lightValue),
                    StationCastBand(MainLightRealtimeShadow(PetShadowCoord(shadowReceiver))));
#if defined(PET_FACE)
    half4 faceMap = SAMPLE_TEXTURE2D(_FaceShadowMap, sampler_FaceShadowMap, uv);
    half faceWeight = faceControl.b * _FaceMapInfluence;
    half nose = faceMap.a * faceWeight;
    dark = lerp(dark, StationFaceShade(faceMap.rgb, normal, lightDir, forward, up), faceWeight);
    dark = max(dark, nose * 0.90h);
#endif
    half3 lit = _UseRampShadow > 0.5h ? StationRampSwatch(0.98h) : half3(1, 1, 1);
    half3 shade = _UseRampShadow > 0.5h ? StationRampSwatch(0.02h) : _ShadowTint.rgb;
#if defined(PET_FACE)
    shade = lerp(shade, lit, 0.56h);
#elif defined(STATION_CLOTH)
    half luminance = dot(shade, half3(0.2126h, 0.7152h, 0.0722h));
    shade = lerp(lerp(shade, luminance.xxx, 0.72h), lit, 0.15h);
#endif
    half3 tint = lerp(half3(1,1,1), key.color, _MainLightColorInfluence);
    half3 color = baseColor * lerp(lit, shade, dark) * tint;
    color += baseColor * max(SampleSH(lightingNormal), 0) * _IndirectLightStrength;

    half litMask = 1.0h - dark;
    half3 viewDir = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
    half3 halfway = SafeNormalize(lightDir + viewDir);
    if (_SpecIntensity > 0)
    {
        half metallic = saturate(SAMPLE_TEXTURE2D(_MetallicMap, sampler_MetallicMap, uv).r * _MetallicScale);
        half roughness = saturate(SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, uv).r * _RoughnessScale);
        half spec = pow(saturate(dot(normal, halfway)), max(_SpecPower, 1));
        spec = PetBandStep(spec, 0.6h) * lerp(1.0h, 0.15h, roughness) * litMask;
        color += lerp(_SpecColor.rgb, baseColor, metallic) * spec * _SpecIntensity * tint;
    }
#if defined(PET_HAIR)
    if (_HairHighlightIntensity > 0 && dot(input.tangentWS, input.tangentWS) > 0.01)
    {
        half3 tangent = SafeNormalize(SafeNormalize(input.tangentWS) + normal * _HairAnisoShift);
        half th = dot(tangent, halfway);
        half highlight = pow(sqrt(saturate(1 - th * th)), max(_HairHighlightExponent, 1));
        color += _HairHighlightColor.rgb * PetBandStep(highlight, 0.6h) * _HairHighlightIntensity * litMask;
    }
#endif
    color *= _Brightness;
#if defined(PET_FACE)
    // The chin and neck share a mesh. A UV mask follows the actual jaw where
    // the external silhouette pass cannot draw an internal contour.
    color *= lerp(half3(1, 1, 1), half3(0.97h, 0.91h, 0.87h), nose);
    half jaw = smoothstep(0.18h, 0.84h, faceControl.g);
    color = lerp(color, _OutlineColor.rgb, jaw * 0.64h * _OutlineColor.a);
#endif
    return half4(MixFog(color, input.fogFactor), 1);
}
#endif