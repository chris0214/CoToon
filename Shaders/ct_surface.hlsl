// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
float _VRChatMirrorMode;

#ifndef OUTLINE
float CTSampleLinearEyeDepth(float2 uv)
{
    // FromPixelInput already flips the normalized UV for the projection.
    uv = saturate(uv);
    #ifdef CT_URP
    uv = ClampAndScaleUVForBilinear(UnityStereoTransformScreenSpaceTex(uv), _CameraDepthTexture_TexelSize.xy);
    float depth = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r;
    #else
    float depth = SampleDepth(ClampScreenUV(uv));
    #endif
    if (SCIsPerspective())
    {
        #ifdef CT_URP
        return LinearEyeDepth(depth, _ZBufferParams);
        #else
        return LinearEyeDepth(depth);
        #endif
    }
    #if UNITY_REVERSED_Z
    depth = 1.0 - depth;
    #endif
    return lerp(_ProjectionParams.y, _ProjectionParams.z, depth);
}

// Pixel widths use a 1080-line reference. The outward direction belongs to
// the surface, never the light, so opposing lights can share the same test.
half CTContourDepth(float3 position, float3 normal, float3 view, float2 uv, float grazing, bool hasDepth)
{
    // In depth-only mode the normal selects a search direction, never intensity.
    bool depthOnly = _ScreenRimQuality == 3;
    float silhouette = depthOnly ? 1.0 : smoothstep(0.22, 0.74, grazing);
    if (silhouette <= 0.0) return 0;
    float fallback = depthOnly ? 0.0 : smoothstep(0.58, 0.99, grazing);
    if (!hasDepth || _ScreenRimQuality == 2) return fallback * fallback;

    float3 n = dot(normal, view) < 0.0 ? -normal : normal;
    float2 axis = mul((float3x3)SC_W2V(), n).xy;
    axis *= rsqrt(max(dot(axis,axis), 1e-6));
    float z = abs(mul(SC_W2V(), float4(position,1)).z);
    float center = CTSampleLinearEyeDepth(uv);
    // Transparent receivers and unrelated foreground depth cannot define a silhouette.
    if (abs(center-z) > max(0.018, z*0.018)) return fallback*fallback;

    float scale = !depthOnly && SCIsPerspective() ? clamp(1.6/max(z,0.1),0.50,1.35) : 1.0;
    float2 texel = rcp(max(_ScreenParams.xy,1.0));
    #if defined(UNITY_SINGLE_PASS_STEREO) && !defined(CT_URP)
        texel.x *= 0.5;
    #endif
    float2 delta = axis * texel * (_CTScreenRimWidth * _ScreenParams.y / 1080.0 * scale);
    float separation = _CTScreenRimDepth * (depthOnly ? 1.0 : clamp(z*0.6,0.75,2.5));
    float coverage = 0;
    #ifdef UNITY_PASS_FORWARDADD
        int count = depthOnly ? 8 : (_ScreenRimQuality == 1 ? 2 : 4);
    #else
        int count = _ScreenRimQuality == 1 ? 4 : 8;
    #endif
    [loop] for (int j=0; j<count; j++)
    {
        float2 sampleUV = uv + delta * ((j+0.5)/count);
        float dz = CTSampleLinearEyeDepth(sampleUV) - center;
        coverage += smoothstep(separation, separation*2.0, dz);
    }
    return (coverage/count) * silhouette;
}
#endif

half CTScreenRim(float3 position, half3 normal, half3 viewDirection, float2 depthUV, bool isMirror)
{
    #ifdef OUTLINE
    return 0.0;
    #else
    float grazing = 1.0 - saturate(abs(dot(normal, viewDirection)));
    #ifdef CT_URP
    bool hasDepth = all(_CameraDepthTexture_TexelSize.zw > 1.0);
    #else
    bool hasDepth = SCIsFrameDepthGenerated();
    #endif
    float rim = 0.0;
    [branch] if (_ScreenRimQuality == 3)
    {
        if (_CTScreenRimStrength <= 0 || isMirror || !hasDepth) return 0.0;
        return CTContourDepth(position, normal, viewDirection, depthUV, 0.0, true);
    }
    [branch] if (_CTScreenRimStrength > 0.0)
    {
        rim = CTContourDepth(position, normal, viewDirection, depthUV, grazing, hasDepth && !isMirror);
        // Fade inward along curved surfaces without widening the depth taps.
        // The same attenuated lamp colors drive both the core and the soft edge.
        float wrap = grazing * grazing * smoothstep(0.12, 0.48, grazing);
        rim += (1.0 - rim) * (_CTScreenRimWrap * wrap);
    }
    #ifndef UNITY_PASS_FORWARDADD
    else if (isMirror || !hasDepth || _ScreenRimQuality == 2)
    {
        float edge = smoothstep(0.25, 0.9, grazing);
        rim = edge * edge;
    }
    else
    {
        float silhouette = smoothstep(0.15, 0.75, grazing);
        [branch] if (silhouette > 0.0)
        {
            float random = frac(sin(dot(depthUV, float2(12.9898, 78.233))) * 36203.4357);
            float3 viewNormal = CTSafeNormalize(mul((float3x3)SC_W2V(), normal), 0.0);
            float eyeDepth = abs(mul(SC_W2V(), float4(position, 1.0)).z);
            float clampedW = SCIsPerspective() ? clamp(eyeDepth, 0.9, 6.0) : 1.0;
            float2 offset = viewNormal.xy * (abs(SC_V2P()._m00_m11) / clampedW) * 0.015;
            offset *= min(1.0, 0.018 / max(length(offset), 1e-6));
            int taps = _ScreenRimQuality == 1 ? 4 : 8;
            [loop] for (int count = 0; count < taps; count++)
            {
                float2 uv = depthUV + offset * ((count + random) / taps);
                float depth = CTSampleLinearEyeDepth(uv);
                rim += saturate((depth - eyeDepth - 0.2) * 2.0);
            }
            rim = (rim / taps) * silhouette;
        }
    }
    #endif
    return rim;
    #endif
}

#ifdef OUTLINE
half3 CTOutlineColor(half3 albedo)
{
    float luma = CTLuminance(albedo);
    float3 saturated = max(lerp(float3(luma, luma, luma), albedo, _OutlineSatBoost), 0.0);
    return lerp(_OutlineColor.rgb, saturated * (1.0 - _OutlineDarken), _OutlineAlbedoTint);
}
#endif

half4 frag(v2f i, bool isFront : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    SCPositionAndDirection camera = SCGetCameraData();
    SCPositionAndDirection head = SCGetHeadData();
    SCPositionAndDirection headBone = SCGetHeadBoneData();
    SCVertexData vertex = FromPixelInput(i, camera, head, headBone, SCTangentScale(), isFront);
    vertex.shadowOffset = _CTShadowBias * 0.5;

    SCCustomData cd = (SCCustomData)0;
    cd.isMirror = _VRChatMirrorMode > 0.5;
    cd.screenrim = CTScreenRim(vertex.position, vertex.N, vertex.V, vertex.uvDepth, cd.isMirror);

    SCShadingData sd;
    sd.L = 0;
    sd.lightColor = 0;
    sd.shadow = 1;
    sd.add = 0;
    sd.postadd = 0;
    sd.uv = vertex.uv[0].xy;
    sd.albedoAlpha = SCSample(_BaseTexture, sampler_BaseTexture, sd.uv);
    sd.mask = SCSample(_SharedMask, sampler_BaseTexture, sd.uv);
    sd.roughness = _Roughness;
    sd.normalMapWithRoughness = _NormalMapWithRoughness;
    sd.N = SCUnpackNormalAndRoughness(SCSample(_NormalMap, sampler_BaseTexture, sd.uv), _NormalScale, sd.roughness, sd.normalMapWithRoughness);
    sd.N_detail = sd.N;
    sd.maskTexture = _SharedMask;
    sd.gradientsTexture = _SharedGradients;

    __SC_PHASE_base__

    sd.albedoAlpha = saturate(sd.albedoAlpha);
    sd.col = sd.albedoAlpha;
    sd.N = CTSafeNormalize(mul(sd.N, vertex.TBN), vertex.N);
    sd.N_detail = CTSafeNormalize(mul(sd.N_detail, vertex.TBN), sd.N);
    sd.T = CTSafeNormalize(vertex.T - sd.N_detail * dot(sd.N_detail, vertex.T), vertex.T);
    sd.B = CTSafeNormalize(cross(sd.N_detail, sd.T) * vertex.crossDirection * SCTangentScale(), vertex.B);
    sd.roughness = saturate(_NormalMapWithRoughness ? sd.roughness : _Roughness);
    half3 dx = ddx(sd.N);
    half3 dy = ddy(sd.N);
    half dxy = max(dot(dx, dx), dot(dy, dy));
    half3 dxDetail = ddx(sd.N_detail);
    half3 dyDetail = ddy(sd.N_detail);
    dxy = max(dxy, max(dot(dxDetail, dxDetail), dot(dyDetail, dyDetail)));
    sd.roughness = max(sd.roughness, saturate(dxy / (5.0 * dxy + 0.002) * 0.5));

    SCLightData lightSum = (SCLightData)0;
    half3 env = 0;
    ctReceive = _CastShadowReceive * (_CastShadowUseMask ? saturate(sd.mask[min(_CastShadowMaskChannel, 3u)]) : 1.0);
    SCCalculateAllLights(lightSum, env, sd, cd, vertex, i);
    #ifdef UNITY_PASS_FORWARDADD
    sd.lightColor = CTSoftShoulderColor(lightSum.color, _AddLightLimit);
    half3 lightSpecular = sd.postadd;
    #else
    sd.lightColor = CTSoftShoulderColor(env + lightSum.color, _LightMaxLimit);
    #endif

    __SC_PHASE_modifylight__

    #ifdef OUTLINE
    float3 stroke = CTOutlineColor(sd.albedoAlpha.rgb);
    float facing = saturate(0.5 + 0.5 * dot(sd.N, sd.L));
    float3 response = lerp(stroke * 0.65, lerp(stroke, sd.albedoAlpha.rgb, 0.38), facing);
    sd.col.rgb = lerp(stroke, response, _OutlineLightResponse) * (sd.lightColor + cd.vertexLightDiffuse);
    [branch] if (_OutlineDynamic > 0.0)
    {
        // Preserve ink in shade. Incident light lifts the exposed side only,
        // without adding an emission floor or sampling another texture.
        float3 dye = lerp(stroke, sd.albedoAlpha.rgb, 0.4 * _OutlineLightResponse);
        #ifdef UNITY_PASS_FORWARDADD
            float3 dynamicInk = dye * CTSoftShoulderColor(cd.rimLight, _AddLightLimit) * _OutlineLocalLight;
        #else
            float3 baseInk = stroke * CTSoftShoulderColor(env + 0.32 * lightSum.color, _LightMaxLimit);
            float3 dynamicInk = baseInk + dye * CTSoftShoulderColor(cd.rimLight, _LightMaxLimit);
            dynamicInk = CTSoftShoulderColor(dynamicInk, _LightMaxLimit);
        #endif
        sd.col.rgb = lerp(sd.col.rgb, dynamicInk, _OutlineDynamic);
    }
    #else
    #ifndef UNITY_PASS_FORWARDADD
    half3 unshaded = sd.col.rgb;
    #endif

    __SC_PHASE_shade__

    #if defined(SHADOWS_SCREEN) || defined(SHADOWS_DEPTH) || defined(SHADOWS_CUBE) || defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    sd.col.rgb *= CTCastColor(1.0 - cd.castOcclusion, cd.castEdge);
    #endif

    // The light already includes real shadow visibility. Keep the iris texture
    // and its own reflection/additive effects, without the skin ramp or tint.
    float sclera = 0.0;
    [branch] if (_CTScleraNeutral != 0)
    {
        float2 eyes = saturate(SCSample(_CTScleraMask, sampler_BaseTexture, vertex.uv[0].xy).rg);
        sclera = eyes.r;
        if (_CTScleraNeutral == 2)
            sd.col.rgb = lerp(sd.col.rgb, sd.albedoAlpha.rgb, eyes.g);
    }

    #ifdef UNITY_PASS_FORWARDADD
        sd.col.rgb = sd.col.rgb * sd.lightColor + lightSpecular + cd.transmission;
        float limit = _AddLightLimit;
    #else
    sd.col.rgb = CTLiftBakedRamp(sd.col.rgb, unshaded, cd);

    __SC_PHASE_reflection__

    __SC_PHASE_add__

        #ifdef CT_FUR
        float furRim = pow(saturate(1.0 - abs(dot(sd.N, vertex.V))), _FurRimFresnelPower);
        sd.add += saturate(i.customV2f.furVector.z) * furRim * lerp(1.0, saturate(1.0 - sd.lightColor), _FurRimAntiLight) * _FurRimColor.rgb;
        #endif

        sd.col.rgb = (sd.col.rgb + sd.add) * sd.lightColor +
            sd.albedoAlpha.rgb * (cd.ltcgiDiffuse + cd.vertexLightDiffuse) +
            sd.postadd + cd.ltcgiSpecular + cd.vertexLightSpec + cd.transmission;
        // Preserve the iris pattern, not a flat minimum RGB or an extra light per pass.
        if (_EyeLightFloor > 0.0)
        {
            float region = _EyeFloorMask == 0 ? 1.0 : saturate(sd.mask[min(_EyeFloorMask - 1u, 3u)]);
            sd.col.rgb = max(sd.col.rgb, sd.albedoAlpha.rgb * (_EyeLightFloor * region));
        }
        float limit = _LightMaxLimit;
    #endif
    #ifdef UNITY_PASS_FORWARDADD
    float3 localRim = 0;
    #endif
    [branch] if (_CTScreenRimStrength > 0.0 && cd.screenrim > 0.0)
    {
        float region = _CTScreenRimMask == 0 ? 1.0 : saturate(sd.mask[min(_CTScreenRimMask-1u,3u)]);
        float3 edge = cd.rimLight * _CTScreenRimTint.rgb * (_CTScreenRimStrength * cd.screenrim * region);
        float peak = CTPeak(edge);
        #ifdef UNITY_PASS_FORWARDADD
            // Keep a separate, bounded contribution for a saturated side light.
            // White lights still pass through the full anti-overexposure curve.
            float chroma = (peak-min(edge.r,min(edge.g,edge.b))) / max(peak,1e-5);
            float separate = saturate(_ExtraLightGuard * chroma);
            localRim = separate * edge / (1.0 + 3.5*peak);
            edge *= 1.0 - separate;
        #endif
        sd.col.rgb += edge / (1.0 + peak);
    }
    [branch] if (_HighlightProtection > 0.0)
        sd.col.rgb = lerp(sd.col.rgb, CTSoftShoulderColor(sd.col.rgb, limit), _HighlightProtection) + cd.emission;

    // Neutralize only the sclera pigment. Lamps, ambient light and fog keep
    // their color. The fringe overlay shadows both eye regions afterwards.
    [branch] if (_CTScleraNeutral != 0)
    {
        float3 incident = sd.lightColor;
        #ifndef UNITY_PASS_FORWARDADD
            incident += cd.ltcgiDiffuse + cd.vertexLightDiffuse;
        #else
            localRim *= 1.0 - sclera;
        #endif
        float3 litWhite = CTLuminance(sd.albedoAlpha.rgb) * max(incident, 0.0);
        litWhite = lerp(litWhite, CTSoftShoulderColor(litWhite, limit), _HighlightProtection);
        sd.col.rgb = lerp(sd.col.rgb, litWhite, sclera);
    }
    #endif

    __SC_PHASE_postpixel__

    #ifdef UNITY_PASS_FORWARDADD
    // Only this lamp is available here. Roll off its peak, keeping RGB ratios
    // and the zero-light slope. Base lighting and emission stay independent.
    if (_ExtraLightGuard > 0.0)
        sd.col.rgb *= rcp(1.0 + 16.0 * _ExtraLightGuard * max(0.0, CTPeak(sd.col.rgb)));
    #ifndef OUTLINE
        sd.col.rgb += localRim;
    #endif
    #endif

    #ifdef CT_FUR
    half furDepth = i.customV2f.furVector.z;
    sd.col.a = saturate((SCSampleRepeat(_FurNoiseMask, sd.uv * _FurNoiseTiling).r - furDepth * abs(furDepth)) * 3.0);
    if (sd.col.a == 0) discard;
    #else
    if (_RenderingMode == 0)
    {
        sd.col.a = 1;
    }
    else if (_RenderingMode == 1)
    {
        sd.col.a = CTCutoutAlpha(sd.col.a, i.pos.xy);
    }
    else if (_RenderingMode == 2)
    {
        clip(sd.col.a - _Cutoff);
    }
    #endif

    #ifdef CT_URP
    sd.col.rgb = MixFog(sd.col.rgb, InitializeInputDataFog(float4(vertex.position, 1.0), i.fogFactor));
    #else
    UNITY_APPLY_FOG(i.fogCoord, sd.col);
    #endif
    return sd.col;
}
