// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
bool procedural = _ShadeMode == 1;
[branch] if (procedural || _ShadeGradientIndex >= 0)
{
    half2 shadeRange = procedural ? half2(0, 1) : _ShadeGradientRange.xy;
    half4 sdfMap = 1;
    if (_SDFType == 1 || _SDFType == 2) sdfMap = SCSample(_SDFMap, sampler_BaseTexture, sd.uv);
    half3 L = sd.L;
    half3 L_Shade = CTSafeNormalize(lerp(L - headBone.up * dot(L, headBone.up), L, sdfMap.b), L);
    half NdotL_N = dot(sd.N,L_Shade);
    half NdotL_Detail = dot(sd.N_detail,L_Shade);
    half NdotL = min(NdotL_N * 0.5 + 0.5, shadeRange.y) + (NdotL_Detail - NdotL_N) * (shadeRange.y - shadeRange.x) * 0.5 * _ShadeDetailNormal;

    // SDF Shade
    if(_SDFType == 1)
    {
        half sdf = dot(L.xz, headBone.left.xz) < 0 ? sdfMap.g : sdfMap.r;

        half3 faceF = headBone.forward;
        faceF.y *= _SDFBlendVertical;
        faceF = dot(faceF,faceF) == 0 ? 0 : normalize(faceF);

        half3 faceL = L.xyz;
        faceL.y *= _SDFBlendVertical;
        faceL = dot(faceL,faceL) == 0 ? 0 : normalize(faceL);

        half lnSDF = dot(faceL,faceF);
        NdotL = lerp(saturate(lnSDF * 0.5 + sdf * 0.5 + 0.25), NdotL, sdfMap.b);
    }
    if(_SDFType == 2)
    {
        half NdotR = dot(sd.N, headBone.right);
        half3 side = NdotR > 0 ? headBone.right : headBone.left;
        half LdotS = dot(L, side);
        half LdotU = dot(L, headBone.up);
        bool isShadow = LdotS < 0;

        float _SDFSharpen = 0.5 - 0.5 * sdfMap.b;
        shadeRange.xy = lerp(shadeRange.xy, (shadeRange.x + shadeRange.y) * 0.5, _SDFSharpen);

        sdfMap.rg *= saturate(abs(LdotS) * 4 - 1.0);

        if (isShadow) NdotL -= sdfMap.r * saturate((NdotL_N * 0.5 + 0.5 - shadeRange.y) * 4);
        if (!isShadow) NdotL += sdfMap.r;
        if (isShadow) NdotL += sdfMap.g * abs(NdotR) * sqrt(abs(NdotR));

        NdotL = (NdotL - shadeRange.x) / (1-_SDFSharpen) + shadeRange.x;
    }
    if (_SDFType == 3)
    {
        float3 up = CTSafeNormalize(headBone.up, float3(0, 1, 0));
        float3 baseForward = CTSafeNormalize(headBone.forward - up * dot(headBone.forward, up), headBone.forward);
        float sine, cosine;
        sincos(radians(_SDFHeadYawOffset), sine, cosine);
        float3 faceForward = baseForward * cosine + cross(up, baseForward) * sine;
        float3 faceRight = cross(up, faceForward);
        float3 planarLight = CTSafeNormalize(L - up * dot(L, up), faceForward);
        bool mirrorUV = (dot(planarLight, faceRight) < 0.0) != (_SDFFlipX != 0);
        float2 sdfUV = float2(mirrorUV ? 1.0 - sd.uv.x : sd.uv.x, sd.uv.y);
        float sdfThreshold = saturate(SCSample(_SDFMap, sampler_BaseTexture, sdfUV).r + _SDFThresholdOffset);
        float lightAngle = saturate(0.5 - 0.5 * dot(planarLight, faceForward));
        float edge = max(_SDFSoftness, 0.005);
        float faceLight = smoothstep(-edge, edge, sdfThreshold - lightAngle);
        NdotL = lerp(shadeRange.x, shadeRange.y, faceLight);
    }
    float span = max(shadeRange.y - shadeRange.x, 1e-5);
    float boundary = (NdotL - shadeRange.x) / span - 0.5;
    [branch] if (_ShadeMode == 0)
    {
        NdotL = min(NdotL, _ShadeGradientRange.y);
        half shade = saturate(NdotL) * (sd.shadow * (_ShadeGradientRange.y - _ShadeGradientRange.x) + _ShadeGradientRange.x) / max(_ShadeGradientRange.y, 1e-5);
        sd.shadow *= saturate((NdotL - shadeRange.x) / span);
        sd.col.rgb *= SCSampleClamp(sd.gradientsTexture, float2(shade, 0.5), _ShadeGradientIndex).rgb;
    }
    else
    {
        boundary += _ShadeShift;
        float width = max(_ShadeSoftness, 0.001);
        float lit = smoothstep(-width, width, boundary);
        // At full protection use the darker contribution, not two multiplied ramps.
        float darkest = min(sd.shadow, lit);
        sd.shadow = lerp(sd.shadow * lit, darkest, _ShadeOverlapProtection);
        float3 ramp = lerp(0.55, 1.0, sd.shadow);
        [branch] if (!procedural)
        {
            float u = saturate(lerp(shadeRange.x, shadeRange.y, sd.shadow));
            ramp = SCSampleClamp(sd.gradientsTexture, float2(u, 0.5), _ShadeGradientIndex).rgb;
        }
        float3 shaded = max(lerp(1.0, ramp, _ShadeContrast), 0.0);
        shaded *= lerp(_ShadeShadowTint.rgb, 1.0, sd.shadow);
        float edge = 1.0 - smoothstep(0.0, max(_ShadeTermWidth, 0.001), abs(boundary));
        sd.col.rgb *= shaded + _ShadeTermColor.rgb * (edge * _ShadeTermStrength);
    }
    #ifndef UNITY_PASS_FORWARDADD
    float shadowWeight = 1.0 - sd.shadow;
    float luma = CTLuminance(sd.col.rgb);
    [branch] if (_ShadeHue != 0.0)
    {
        // Rotate the chroma around gray, then restore the original luminance.
        float s, c;
        sincos(radians(_ShadeHue * shadowWeight), s, c);
        float3 axis = float3(0.57735027, 0.57735027, 0.57735027);
        float3 rgb = sd.col.rgb;
        float3 rotated = rgb * c + cross(axis, rgb) * s + axis * dot(axis, rgb) * (1.0 - c);
        sd.col.rgb = max(rotated + (luma - CTLuminance(rotated)), 0.0);
    }
    sd.col.rgb = max(lerp(float3(luma, luma, luma), sd.col.rgb, 1.0 + 0.35 * shadowWeight * _ShadeChromaPurify), 0.0);
    float roomLuma = CTLuminance(cd.bakedEnvColor);
    float3 roomTint = clamp(cd.bakedEnvColor / max(roomLuma, 1e-4), 0.75, 1.25);
    float tintWeight = shadowWeight * _ShadeEnvTint * smoothstep(0.0, 0.03, roomLuma);
    sd.col.rgb *= lerp(1.0, roomTint, tintWeight);
    #endif
}
