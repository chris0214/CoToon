#define CT_URP
#include "ct_lighting_common.hlsl"

#ifdef MAIN_LIGHT_CALCULATE_SHADOWS
float CTFilterMain(InputData inputData, half4 mask, float center)
{
    float4 coord = inputData.shadowCoord;
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
    bool valid = coord.w > 0.0 && all(_CameraDepthTexture_TexelSize.zw > 1.0);
    float2 texel = _CameraDepthTexture_TexelSize.xy * coord.w;
    float depth = SampleSceneDepth(coord.xy / max(coord.w, 1e-5));
    half baked = 1.0;
    #ifdef CALCULATE_BAKED_SHADOWS
    baked = BakedShadow(mask, _MainLightOcclusionProbes);
    #endif
    #else
    bool valid = !(BEYOND_SHADOW_FAR(coord)) && all(_MainLightShadowmapSize.xy > 0.0);
    float2 texel = _MainLightShadowmapSize.xy;
    #endif
    float2x2 rotation = CTShadowRotation(inputData.positionWS);
    float sum = center, weight = 1.0;
    float fade = GetMainLightShadowFade(inputData.positionWS);
    int count = valid && fade < 1.0 ? (_CastShadowQuality ? 8 : 4) : 0;
    [loop] for (int k = 0; k < count; ++k)
    {
        float4 tap = coord;
        tap.xy += mul(rotation, CTPoisson[k]) * texel;
        #if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
        if (any(tap.xy <= 0.0) || any(tap.xy >= tap.w)) continue;
        float neighbor = SampleSceneDepth(tap.xy / tap.w);
        if (abs(neighbor - depth) > max(1e-5, abs(depth) * 0.015)) continue;
        float2 uv = UnityStereoTransformScreenSpaceTex(tap.xy / tap.w);
        #if defined(UNITY_PRETRANSFORM_TO_DISPLAY_ORIENTATION)
        uv = RemovePretransformRotation(uv);
        #endif
        float value = SAMPLE_TEXTURE2D_X_LOD(_ScreenSpaceShadowmapTexture, sampler_PointClamp, uv, 0).x;
        sum += MixRealtimeAndBakedShadows(value, baked, fade);
        #else
        if (any(tap.xy <= texel) || any(tap.xy >= 1.0 - texel)) continue;
        #if defined(_MAIN_LIGHT_SHADOWS_CASCADE)
        if (any(floor(tap.xy * 2.0) != floor(coord.xy * 2.0))) continue;
        #endif
        sum += MainLightShadow(tap, inputData.positionWS, mask, _MainLightOcclusionProbes);
        #endif
        weight += 1.0;
    }
    return sum / weight;
}
#endif

Light CTGetMainLight(InputData inputData, half4 mask, AmbientOcclusionFactor ao, inout SCCustomData cd)
{
    Light mainLight = GetMainLight(inputData, mask, ao);
    #ifdef _LIGHT_LAYERS
    if (!IsMatchingLightLayer(mainLight.layerMask, GetMeshRenderingLayer())) return mainLight;
    #endif
    #ifdef MAIN_LIGHT_CALCULATE_SHADOWS
    [branch] if (_CastShadowBlurRadius > 0.0 && _CastShadowReceive > 0.0 && mainLight.distanceAttenuation > 0.0 && !cd.isMirror)
        mainLight.shadowAttenuation = CTFilterMain(inputData, mask, mainLight.shadowAttenuation);
    float edge;
    mainLight.shadowAttenuation = CTReceiveMainShadow(mainLight.shadowAttenuation, edge);
    if (mainLight.distanceAttenuation > 0.0 && any(mainLight.color > 0.0))
    {
        cd.castOcclusion = 1.0 - mainLight.shadowAttenuation;
        cd.castEdge = edge;
    }
    #endif
    cd.mainShadowVisibility = mainLight.shadowAttenuation;
    cd.mainLightUnshadowedLuma = CTLuminance(mainLight.color) * mainLight.distanceAttenuation;
    return mainLight;
}

void SCCalculateEnvironmentLight(inout SCLightData lightSum, inout half3 env,
    inout SCShadingData sd, inout SCCustomData cd, SCVertexData vertex,
    half4 SHAr, half4 SHAg, half4 SHAb, half4 SHBr, half4 SHBg, half4 SHBb, half4 SHC)
{
    float realEnergy = CTLuminance(lightSum.color);
    float3 probeColor, probeDirection, probeSpecular;
    float3 probeEnv = CTDecodeEnvironmentSH(sd, cd, vertex, SHAr, SHAg, SHAb, SHBr, SHBg, SHBb,
        probeColor, probeDirection, probeSpecular);
    cd.bakedEnvColor = max(float3(env) + probeColor, 0.0);
    sd.shadow *= CTMainShadowRamp(cd.mainShadowVisibility, cd.mainLightUnshadowedLuma, cd.bakedEnvColor);
    cd.bakedOnlyRatio = CTBakedOnlyRatio(cd.bakedEnvColor, realEnergy);
    lightSum.direction += probeDirection;
    CTApplyBakedSpecular(sd, cd, vertex, probeDirection, probeSpecular);
    env = CTApplyDarkFloor(env + probeEnv, cd.bakedEnvColor, realEnergy, sd);
    sd.L = CTAdaptiveDirection(lightSum.direction, realEnergy, vertex);
}

Light CTAdditionalLight(uint index, float3 positionWS)
{
    return GetAdditionalLight(index, positionWS);
}

Light CTAdditionalLight(uint index, InputData inputData, half4 mask, AmbientOcclusionFactor ao)
{
    Light light = GetAdditionalLight(index, inputData, mask, ao);
    #if defined(_ADDITIONAL_LIGHT_SHADOWS)
    // A clustered loop may visit different lights per pixel. Recover coverage
    // from this light's strength instead of differentiating across lanes.
    float edge = 0.0;
    [branch] if (_CastShadowEdgeSSS > 0.0 && ctReceive > 0.0)
    {
        #if USE_CLUSTER_LIGHT_LOOP
        int slot = index;
        #else
        int slot = GetPerObjectLightIndex(index);
        #endif
        float4 paramsShadow = GetAdditionalLightShadowParams(slot);
        float strength = paramsShadow.x * (1.0 - GetAdditionalLightShadowFade(inputData.positionWS));
        if (paramsShadow.w >= 0.0 && strength > 0.001)
            edge = strength * CTShadowEdge(1.0 - (1.0 - light.shadowAttenuation) / strength);
    }
    light.shadowAttenuation = CTReceiveShadow(light.shadowAttenuation);
    light.color *= CTCastColor(light.shadowAttenuation, edge);
    #endif
    return light;
}

// Scope both hooks to ShaderCore's light collector, including its vertex overload.
#define GetAdditionalLight CTAdditionalLight
#define GetMainLight(inputData,mask,ao) CTGetMainLight(inputData,mask,ao,cd)
#include "Packages/jp.lilxyzw.shadercore/ShaderLibrary/urp_lighting.hlsl"
#undef GetMainLight
#undef GetAdditionalLight
#include "ct_surface.hlsl"
