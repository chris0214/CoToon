// BIRP lighting collection. Unity lightmap paths adapted from lilxyzw/Shader-Core.
#include "ct_lighting_common.hlsl"

#ifdef UNITY_PASS_FORWARDBASE
#define LV_SHARED_CLAMP_SAMPLER sampler_linear_clamp
#define VRCLV_DISABLE_CLUSTERING
#include "ThirdParty/VRCLightVolumes/LightVolumes.cginc"

#ifndef OUTLINE
#define LTCGI_AVATAR_MODE
#define LTCGI_FAST_SAMPLING
#define LTCGI_DISABLE_LUT2
#define LTCGI_STATIC_TEXTURES
#define LTCGI_SAMPLER sampler_trilinear_clamp
#include "ThirdParty/LTCGI/LTCGI.cginc"
#endif

bool CTLoadLightVolumes(float3 position, float3 head, half3 normal, half3 detailNormal,
    out half4 SHAr, out half4 SHAg, out half4 SHAb)
{
    bool enabled = _UseVRCLightVolumes && LightVolumesEnabled() > 0.5;
    float3 l0 = 0, r = 0, g = 0, b = 0;
    [branch] if (enabled)
    {
        #ifndef LIGHTMAP_ON
        LV_LightVolumeRegularSH(position, l0, r, g, b);
        #endif
        LV_LightVolumeAdditiveSH(position, l0, r, g, b);
        float3 pointNormal = CTSafeNormalize(lerp(head, normal, _BakedNormalBlend), normal);
        pointNormal = CTSafeNormalize(lerp(pointNormal, detailNormal, 0.2 * _BakedNormalBlend), normal);
        LV_PointLightVolumeSH(position, pointNormal, 1.0, l0, r, g, b);
    }
    SHAr = half4(r, l0.r);
    SHAg = half4(g, l0.g);
    SHAb = half4(b, l0.b);
    return enabled;
}

void CTLoadUnityProbes(float3 worldPos, out half4 SHAr, out half4 SHAg, out half4 SHAb,
    out half4 SHBr, out half4 SHBg, out half4 SHBb, out half4 SHC)
{
    SHAr = SHAg = SHAb = SHBr = SHBg = SHBb = SHC = 0;
    #ifndef LIGHTMAP_ON
        #if UNITY_LIGHT_PROBE_PROXY_VOLUME
        [branch] if (unity_ProbeVolumeParams.x == 1.0)
        {
            // Same atlas layout as Unity's SHEvalLinearL0L1_SampleProbeVolume.
            float3 pos = unity_ProbeVolumeParams.y == 1.0 ?
                mul(unity_ProbeVolumeWorldToObject, float4(worldPos, 1.0)).xyz : worldPos;
            float3 uv = (pos - unity_ProbeVolumeMin.xyz) * unity_ProbeVolumeSizeInv.xyz;
            float inset = 0.5 * unity_ProbeVolumeParams.z;
            uv.x = clamp(uv.x * 0.25, inset, 0.25 - inset);
            SHAr = UNITY_SAMPLE_TEX3D_SAMPLER(unity_ProbeVolumeSH, unity_ProbeVolumeSH, uv);
            uv.x += 0.25;
            SHAg = UNITY_SAMPLE_TEX3D_SAMPLER(unity_ProbeVolumeSH, unity_ProbeVolumeSH, uv);
            uv.x += 0.25;
            SHAb = UNITY_SAMPLE_TEX3D_SAMPLER(unity_ProbeVolumeSH, unity_ProbeVolumeSH, uv);
            return;
        }
        #endif
        #if UNITY_SHOULD_SAMPLE_SH
        SHAr = unity_SHAr; SHAg = unity_SHAg; SHAb = unity_SHAb;
        SHBr = unity_SHBr; SHBg = unity_SHBg; SHBb = unity_SHBb; SHC = unity_SHC;
        #else
        float3 sky = max(unity_AmbientSky.rgb, 0.0);
        float3 equator = max(unity_AmbientEquator.rgb, 0.0);
        float3 ground = max(unity_AmbientGround.rgb, 0.0);
        float3 flat = max(UNITY_LIGHTMODEL_AMBIENT.rgb, 0.0);
        if (SCIsGamma())
        {
            sky = GammaToLinearSpace(sky);
            equator = GammaToLinearSpace(equator);
            ground = GammaToLinearSpace(ground);
            flat = GammaToLinearSpace(flat);
        }
        float3 average = (sky + 2.0 * equator + ground) * 0.25;
        if (CTPeak(average) <= 1e-8) average = flat;
        float3 slope = (sky - ground) * 0.5;
        SHAr = half4(0.0, slope.r, 0.0, average.r);
        SHAg = half4(0.0, slope.g, 0.0, average.g);
        SHAb = half4(0.0, slope.b, 0.0, average.b);
        #endif
    #endif
}

void CTCollectLightmaps(SCVertexData vertex, SCShadingData sd, half attenuation,
    out float3 env, out float3 roomColor, out float3 direction, out float3 specularColor)
{
    env = roomColor = direction = specularColor = 0;
    #if defined(LIGHTMAP_ON)
    float2 uvStatic = vertex.uv[1].xy * unity_LightmapST.xy + unity_LightmapST.zw;
    float3 baked = DecodeLightmap(UNITY_SAMPLE_TEX2D(unity_Lightmap, uvStatic));
    roomColor += baked;
    #ifdef DIRLIGHTMAP_COMBINED
    half4 bakedDirTex = UNITY_SAMPLE_TEX2D_SAMPLER(unity_LightmapInd, unity_Lightmap, uvStatic);
    float3 staticDirection = bakedDirTex.xyz * 2.0 - 1.0;
    direction += staticDirection * CTLuminance(baked);
    specularColor += baked * saturate(length(staticDirection));
    baked = DecodeDirectionalLightmap(baked, bakedDirTex, sd.N);
    #endif
    #if defined(LIGHTMAP_SHADOW_MIXING) && !defined(SHADOWS_SHADOWMASK) && defined(SHADOWS_SCREEN)
    float ndl = saturate(dot(sd.N, _WorldSpaceLightPos0.xyz));
    float3 subtracted = baked - ndl * (1.0 - attenuation) * _LightColor0.rgb;
    baked = min(baked, lerp(max(subtracted, unity_ShadowColor.rgb), baked, _LightShadowData.x));
    #endif
    env += baked;
    #endif

    #ifdef DYNAMICLIGHTMAP_ON
    float2 uvDynamic = vertex.uv[2].xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
    float3 dynamicColor = DecodeRealtimeLightmap(UNITY_SAMPLE_TEX2D(unity_DynamicLightmap, uvDynamic));
    roomColor += dynamicColor;
    #ifdef DIRLIGHTMAP_COMBINED
    half4 dynamicDir = UNITY_SAMPLE_TEX2D_SAMPLER(unity_DynamicDirectionality, unity_DynamicLightmap, uvDynamic);
    float3 dynamicDirection = dynamicDir.xyz * 2.0 - 1.0;
    direction += dynamicDirection * CTLuminance(dynamicColor);
    specularColor += dynamicColor * saturate(length(dynamicDirection));
    dynamicColor = DecodeDirectionalLightmap(dynamicColor, dynamicDir, sd.N);
    #endif
    env += dynamicColor;
    #endif
}

void CTCollectVertexLights(inout half3 env, SCShadingData sd, inout SCCustomData cd, SCVertexData vertex)
{
    #ifdef VERTEXLIGHT_ON
    float4 x = unity_4LightPosX0 - vertex.position.x;
    float4 y = unity_4LightPosY0 - vertex.position.y;
    float4 z = unity_4LightPosZ0 - vertex.position.z;
    float4 lengthSquared = x * x + y * y + z * z;
    float4 d = lengthSquared * unity_4LightAtten0;
    float4 attenuation = saturate(saturate((25.0 - d) * 0.111375) / (0.987725 + d));
    float3 diffuse = 0, specular = 0, original = 0;
    [unroll] for (int j = 0; j < 4; j++)
    {
        float3 color = unity_LightColor[j].rgb * attenuation[j];
        #ifdef OUTLINE
        if (_OutlineDynamic > 0.0)
        {
            float3 lampDir = float3(x[j], y[j], z[j]) * rsqrt(max(lengthSquared[j], 1e-8));
            cd.rimLight += CTStrokeIncident(vertex, lampDir, color) * _OutlineLocalLight;
        }
        #endif
        if (_VertexLightPerPixel)
        {
            float3 L = float3(x[j], y[j], z[j]) * rsqrt(max(lengthSquared[j], 1e-8));
            float ndl = saturate(dot(sd.N, L) * 0.5 + 0.5);
            diffuse += color * ndl;
            #ifndef OUTLINE
            half3 prevPostAdd = sd.postadd;
            SCLightData vLight = (SCLightData)0;
            vLight.direction = L;
            vLight.color = color;
            vLight.type = 2;
            CTCollectContour(cd, vertex, L, color);
            CTApplyLightPhase(sd, cd, vertex, vLight);
            specular += sd.postadd - prevPostAdd;
            sd.postadd = prevPostAdd;
            #endif
        }
        else
        {
            #ifdef OUTLINE
            // In dynamic mode the directional term above owns this light.
            original += color * (1.0 - _OutlineDynamic);
            #else
            original += color;
            #endif
        }
    }
    cd.vertexLightDiffuse = CTSoftShoulderColor(diffuse, _AddLightLimit);
    cd.vertexLightSpec = CTSoftShoulderColor(specular, _AddLightLimit);
    env += original;
    #endif
}

#ifndef OUTLINE
float3 CTSafeLTCGIView(float3 normal, float3 view)
{
    if (abs(dot(normal, view)) <= 0.999) return view;
    float3 axis = abs(normal.z) < 0.99 ? float3(0, 0, 1) : float3(0, 1, 0);
    float3 tangent = CTSafeNormalize(cross(axis, normal), float3(1, 0, 0));
    // Keep an existing tangent component on the same side so the nudge cannot cancel it.
    tangent *= dot(tangent, view) < 0.0 ? -1.0 : 1.0;
    return CTSafeNormalize(view + tangent * 0.02, tangent);
}

void CTCollectLTCGI(SCShadingData sd, inout SCCustomData cd, SCVertexData vertex)
{
    [branch] if (!_UseLTCGI || _Udon_LTCGI_GlobalEnable <= 0.001) return;

    float3 diffuseNormal = CTSafeNormalize(lerp(sd.N, sd.N_detail, _LTCGIDetailNormal), sd.N);
    float roughness = clamp((sd.roughness.x + sd.roughness.y) * 0.5, 0.025, 1.0);
    float specMask = saturate(SCRemap(sd.mask[min(_LTCGISpecMaskChannel, 3u)], _LTCGISpecMaskRemap));
    float specWeight = specMask * _LTCGISpecularStrength;
    half3 diffuse = 0, specular = 0, unused = 0;
    [branch] if (_LTCGIDiffuseStrength > 0.0)
        LTCGI_Contribution(vertex.position, diffuseNormal, CTSafeLTCGIView(diffuseNormal, vertex.V),
            roughness, vertex.uv[1].xy, diffuse, specular);
    [branch] if (specWeight > 0.0 && (_LTCGIDiffuseStrength <= 0.0 || dot(diffuseNormal, sd.N_detail) < 0.9999))
    {
        specular = 0;
        LTCGI_Contribution(vertex.position, sd.N_detail, CTSafeLTCGIView(sd.N_detail, vertex.V),
            roughness, vertex.uv[1].xy, unused, specular);
    }

    float grazing = 1.0 - saturate(dot(sd.N_detail, vertex.V));
    float fresnel = 0.04 + 0.96 * grazing * grazing * grazing * grazing * grazing;
    float3 diffuseColor = CTProbeToWorkingColor(CTIsFinite3(diffuse) ? max(float3(diffuse), 0.0) : 0.0);
    float3 specularColor = CTProbeToWorkingColor(CTIsFinite3(specular) ? max(float3(specular), 0.0) : 0.0);
    cd.ltcgiDiffuse = CTSoftShoulderColor(diffuseColor * _LTCGIDiffuseStrength, _LightMaxLimit);
    cd.ltcgiSpecular = CTSoftShoulderColor(specularColor * (specWeight * fresnel), _AddLightLimit);
}
#endif

void SCCalculateEnvironmentLight(inout SCLightData lightSum, inout half3 env,
    inout SCShadingData sd, inout SCCustomData cd, SCVertexData vertex,
    half4 SHAr, half4 SHAg, half4 SHAb, half4 SHBr, half4 SHBg, half4 SHBb, float realEnergy)
{
    float3 probeColor, probeDirection, probeSpecular;
    env += CTDecodeEnvironmentSH(sd, cd, vertex, SHAr, SHAg, SHAb, SHBr, SHBg, SHBb,
        probeColor, probeDirection, probeSpecular);
    cd.bakedEnvColor += probeColor;
    cd.bakedOnlyRatio = CTBakedOnlyRatio(cd.bakedEnvColor, realEnergy);
    lightSum.direction += probeDirection;
    CTApplyBakedSpecular(sd, cd, vertex, probeDirection, probeSpecular);
}
#endif

#if defined(SHADOWS_SCREEN) || (defined(SHADOWS_DEPTH) && defined(SPOT))
float CTShadowFadeAt(float3 position)
{
    #if defined(HANDLE_SHADOWS_BLENDING_IN_GI)
    return 0.0;
    #else
    float z = dot(_WorldSpaceCameraPos - position, UNITY_MATRIX_V[2].xyz);
    return UnityComputeShadowFade(UnityComputeShadowFadeDistance(position, z));
    #endif
}
#endif

#if defined(SHADOWS_SCREEN) && !defined(UNITY_NO_SCREENSPACE_SHADOWS)
float CTReceiverDepth(float2 uv)
{
    float depth = SampleDepth(uv);
    if (SCIsPerspective()) return LinearEyeDepth(depth);
    #if UNITY_REVERSED_Z
    depth = 1.0 - depth;
    #endif
    return lerp(_ProjectionParams.y, _ProjectionParams.z, depth);
}

float CTFilterScreen(float center, SCVertexData vertex)
{
    float2 texel = 1.0 / _ScreenParams.xy;
    float2 uv = vertex.uvDepth;
    #if defined(UNITY_SINGLE_PASS_STEREO)
    // ShaderCore's pixel input is already packed. Only transform the eye bounds.
    texel.x *= 0.5;
    #endif
    float2 lo = UnityStereoTransformScreenSpaceTex(float2(0, 0)) + texel * 0.5;
    float2 hi = UnityStereoTransformScreenSpaceTex(float2(1, 1)) - texel * 0.5;
    float depth = CTReceiverDepth(uv);
    float tolerance = max(0.01, depth * 0.012);
    float receiver = abs(mul(SC_W2V(), float4(vertex.position, 1)).z);
    float2x2 rotation = CTShadowRotation(vertex.position);
    float sum = center, weight = 1.0;
    float fade = CTShadowFadeAt(vertex.position);
    int count = abs(depth - receiver) <= tolerance && fade < 1.0 ? (_CastShadowQuality ? 8 : 4) : 0;
    [loop] for (int k = 0; k < count; ++k)
    {
        float2 tap = clamp(uv + mul(rotation, CTPoisson[k]) * texel, lo, hi);
        float w = saturate(1.0 - abs(CTReceiverDepth(tap) - depth) / tolerance);
        #if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
        float sampleValue = _ShadowMapTexture.SampleLevel(sampler_ShadowMapTexture, float3(tap, unity_StereoEyeIndex), 0).r;
        #else
        float sampleValue = tex2Dlod(_ShadowMapTexture, float4(tap, 0, 0)).r;
        #endif
        sum += UnityMixRealtimeAndBakedShadows(sampleValue, 1.0, fade) * w;
        weight += w;
    }
    return sum / weight;
}
#elif defined(SHADOWS_DEPTH) && defined(SPOT) && defined(SHADOWS_NATIVE)
#ifndef SHADOWMAPSAMPLER_AND_TEXELSIZE_DEFINED
float4 _ShadowMapTexture_TexelSize;
#endif
float CTFilterSpot(float center, SCVertexData vertex)
{
    float4 projected = mul(unity_WorldToShadow[0], float4(vertex.position, 1));
    float3 coord = projected.xyz / max(projected.w, 1e-6);
    float2 texel = abs(_ShadowMapTexture_TexelSize.xy);
    bool valid = projected.w > 0.0 && all(coord > 0.0) && all(coord < 1.0) && all(texel > 0.0);
    float2x2 rotation = CTShadowRotation(vertex.position);
    float sum = center, weight = 1.0;
    float fade = CTShadowFadeAt(vertex.position);
    int count = valid && fade < 1.0 ? (_CastShadowQuality ? 8 : 4) : 0;
    [loop] for (int k = 0; k < count; ++k)
    {
        float2 tap = coord.xy + mul(rotation, CTPoisson[k]) * texel;
        if (any(tap < texel * 0.5) || any(tap > 1.0 - texel * 0.5)) continue;
        float v = UNITY_SAMPLE_SHADOW(_ShadowMapTexture, float3(tap, coord.z));
        sum += UnityMixRealtimeAndBakedShadows(lerp(_LightShadowData.r, 1.0, v), 1.0, fade);
        weight += 1.0;
    }
    return sum / weight;
}
#endif

void SCCalculateAllLights(inout SCLightData lightSum, inout half3 env, inout SCShadingData sd,
    inout SCCustomData cd, SCVertexData vertex, v2f i)
{
    half ctVisibility = UNITY_SHADOW_ATTENUATION(i, vertex.position);
    #if !defined(SHADOWS_SHADOWMASK) && !defined(LIGHTMAP_SHADOW_MIXING)
    #if defined(SHADOWS_SCREEN) && !defined(UNITY_NO_SCREENSPACE_SHADOWS)
    [branch] if (_CastShadowBlurRadius > 0.0 && _CastShadowReceive > 0.0 && !cd.isMirror && SCIsFrameDepthGenerated())
        ctVisibility = CTFilterScreen(ctVisibility, vertex);
    #elif defined(SHADOWS_DEPTH) && defined(SPOT) && defined(SHADOWS_NATIVE)
    [branch] if (_CastShadowBlurRadius > 0.0 && _CastShadowReceive > 0.0)
        ctVisibility = CTFilterSpot(ctVisibility, vertex);
    #endif
    #endif

    #if defined(UNITY_PASS_FORWARDBASE) && defined(LIGHTMAP_ON) && defined(HANDLE_SHADOWS_BLENDING_IN_GI)
    float2 shadowmaskUV = vertex.uv[1].xy * unity_LightmapST.xy + unity_LightmapST.zw;
    half bakedAtten = UnitySampleBakedOcclusion(shadowmaskUV, vertex.position);
    float zDist = dot(_WorldSpaceCameraPos - vertex.position, UNITY_MATRIX_V[2].xyz);
    float fade = UnityComputeShadowFade(UnityComputeShadowFadeDistance(vertex.position, zDist));
    ctVisibility = UnityMixRealtimeAndBakedShadows(ctVisibility, bakedAtten, fade);
    #endif
    float mainShadowVisibility = 1.0;
    #if defined(SHADOWS_SCREEN) || defined(SHADOWS_DEPTH) || defined(SHADOWS_CUBE)
    ctVisibility = CTReceiveMainShadow(ctVisibility, cd.castEdge);
    cd.castOcclusion = 1.0 - ctVisibility;
    mainShadowVisibility = ctVisibility;
    #elif defined(LIGHTMAP_ON) && defined(HANDLE_SHADOWS_BLENDING_IN_GI)
    mainShadowVisibility = ctVisibility;
    #endif

    // Feed only visibility back into AutoLight; retain native cookies and distance falloff.
    #undef UNITY_SHADOW_ATTENUATION
    #define UNITY_SHADOW_ATTENUATION(input,worldPos) ctVisibility
    UNITY_LIGHT_ATTENUATION(attenuation, i, vertex.position);
    #undef UNITY_SHADOW_ATTENUATION

    #if !defined(UNITY_PASS_FORWARDBASE) || !(defined(LIGHTMAP_ON) && defined(LIGHTMAP_SHADOW_MIXING) && !defined(SHADOWS_SHADOWMASK) && defined(SHADOWS_SCREEN))
    SCLightData light = (SCLightData)0;
    light.color = _LightColor0.rgb * attenuation;
    light.direction = CTSafeNormalize(UnityWorldSpaceLightDir(vertex.position), 0.0);
    #if defined(SHADOWS_DEPTH) || defined(SHADOWS_SCREEN) || defined(SHADOWS_CUBE)
    light.useShadow = true;
    #endif
    #if defined(POINT) || defined(POINT_COOKIE)
    light.type = 2;
    #elif defined(SPOT)
    light.type = 3;
    #else
    light.type = 1;
    #endif
    SCCalculateLight(lightSum, sd, cd, vertex, light);
    float realEnergy = CTLuminance(light.color);
    #else
    float realEnergy = 0.0;
    #endif

    #ifdef UNITY_PASS_FORWARDBASE
    half4 SHAr, SHAg, SHAb, SHBr = 0, SHBg = 0, SHBb = 0, SHC = 0;
    bool useVolumes = CTLoadLightVolumes(vertex.position, cd.isMirror ? sd.N : vertex.Head,
        sd.N, sd.N_detail, SHAr, SHAg, SHAb);
    if (!useVolumes) CTLoadUnityProbes(vertex.position, SHAr, SHAg, SHAb, SHBr, SHBg, SHBb, SHC);

    float3 mapEnv, mapColor, mapDirection, mapSpecular;
    CTCollectLightmaps(vertex, sd, attenuation, mapEnv, mapColor, mapDirection, mapSpecular);
    env += mapEnv;
    cd.bakedEnvColor = mapColor;

    __SC_PHASE_customlight__

    SCCalculateEnvironmentLight(lightSum, env, sd, cd, vertex, SHAr, SHAg, SHAb, SHBr, SHBg, SHBb, realEnergy);
    sd.shadow *= CTMainShadowRamp(mainShadowVisibility, CTLuminance(_LightColor0.rgb), cd.bakedEnvColor);
    lightSum.direction += mapDirection;
    CTApplyBakedSpecular(sd, cd, vertex, mapDirection, mapSpecular);
    CTCollectVertexLights(env, sd, cd, vertex);
    #ifndef OUTLINE
    CTCollectLTCGI(sd, cd, vertex);
    #endif
    env = CTApplyDarkFloor(env, cd.bakedEnvColor, realEnergy, sd);
    sd.L = CTAdaptiveDirection(lightSum.direction, realEnergy, vertex);
    #else
    sd.L = light.direction;
    #endif
}
