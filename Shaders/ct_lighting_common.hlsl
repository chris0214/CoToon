// Shared lighting math for BIRP and URP.
// Per-fragment value shared with the two ShaderCore URP light overloads.
static float ctReceive = 1.0;

float CTShadowEdge(float visibility)
{
    float v = saturate(visibility);
    return 4.0 * v * (1.0 - v) * ctReceive;
}

float CTReceiveShadow(float visibility)
{
    // Preserve the endpoints even with offset: outside the shadow there is no tint.
    float v = saturate(visibility);
    v = saturate(v + 4.0 * _CastShadowOffset * v * (1.0 - v));
    float shaped = lerp(v, smoothstep(0.47, 0.53, v), _CastShadowSharpness);
    return ctReceive == 1.0 ? shaped : lerp(1.0, shaped, ctReceive);
}

float CTReceiveMainShadow(float visibility, out float edge)
{
    // Look for a transition before applying the receiver mask. A uniform
    // half-strength shadow or flat distance fade must not turn orange.
    edge = 0.0;
    [branch] if (_CastShadowEdgeSSS > 0.0)
        edge = CTShadowEdge(visibility) * saturate(fwidth(visibility) * 48.0);
    return CTReceiveShadow(visibility);
}

float3 CTCastColor(float visibility, float edge)
{
    return lerp(_CastShadowTint.rgb, 1.0, visibility) + _CastShadowEdgeColor.rgb * (_CastShadowEdgeSSS * edge);
}

static const float2 CTPoisson[8] = {
    float2(-0.64, -0.28), float2(0.37, -0.77), float2(0.71, 0.35), float2(-0.35, 0.78),
    float2(-0.16, -0.91), float2(0.93, -0.18), float2(0.17, 0.46), float2(-0.85, 0.36)
};

float2x2 CTShadowRotation(float3 worldPosition)
{
    // A fixed kernel avoids changing the tap layout when the receiver moves.
    // World coordinates keep both eyes on the same kernel.
    float sine = 0.0, cosine = 1.0;
    [branch] if (!_CastShadowStable)
        sincos(dot(worldPosition, float3(23.3, 38.7, 17.1)), sine, cosine);
    return float2x2(cosine, -sine, sine, cosine) * _CastShadowBlurRadius;
}
bool CTIsFinite3(float3 value)
{
    return all(isfinite(value));
}

float3 CTSafeNormalize(float3 value, float3 fallback)
{
    float lengthSquared = dot(value, value);
    return lengthSquared > 1e-12 && isfinite(lengthSquared) ? value * rsqrt(max(lengthSquared, 1e-12)) : fallback;
}

float CTPeak(float3 color)
{
    return max(color.r, max(color.g, color.b));
}

float CTLuminance(float3 color)
{
    return dot(color, float3(0.2126, 0.7152, 0.0722));
}

float3 CTSoftShoulderColor(float3 color, float limit)
{
    color = CTIsFinite3(color) ? max(color, 0.0) : 0.0;
    float peak = CTPeak(color);
    float knee = limit * 0.65;
    float excess = max(peak - knee, 0.0);
    // Identity through the knee, with slope 1 at the join and limit as the asymptote.
    float compressed = min(peak, knee) + excess / (1.0 + excess / max(limit - knee, 1e-4));
    return color * (compressed / max(peak, 1e-8));
}

float3 CTCameraDirection(SCVertexData vertex)
{
    return CTSafeNormalize(vertex.Head + float3(0.0, 0.68, 0.0), float3(0.0, 1.0, 0.0));
}

float3 CTAdaptiveDirection(float3 lightDirection, float realEnergy, SCVertexData vertex)
{
    const float3 up = float3(0.0, 1.0, 0.0);
    float directionalEnergy = length(lightDirection);
    float weakDirection = 1.0 - smoothstep(0.0, 0.65, max(realEnergy, directionalEnergy));
    float3 fillDirection = up + CTCameraDirection(vertex) * _CameraLightAssist;
    return CTSafeNormalize(lightDirection + fillDirection * (0.15 * weakDirection), up);
}

float3 CTApplyDarkFloor(float3 env, float3 roomColor, float realEnergy, SCShadingData sd)
{
    float floorLevel = _DarkAmbientFloor;
    float roomPeak = CTPeak(roomColor);
    float3 roomTint = roomColor / max(roomPeak, 1e-8);
    float3 tint = lerp(1.0, roomTint, smoothstep(0.0, 0.015, roomPeak));
    float contour = lerp(0.80, 1.0, saturate(sd.N.y * 0.5 + 0.5));
    float fadeForRealtime = 1.0 - smoothstep(0.0, max(2.0 * floorLevel, 1e-4), realEnergy);
    float floorFill = floorLevel * floorLevel / max(CTPeak(env) + floorLevel, 1e-4);
    float3 result = env + tint * (floorFill * contour * fadeForRealtime);
    // Saturated blue can remove almost all luminance from the legacy fill.
    // Top up only the missing luma. Leave the real light and neutral rooms alone.
    if (_DarkTintProtection > 0.0)
    {
        float target = floorLevel * contour * fadeForRealtime;
        float missing = max(target - CTLuminance(result), 0.0);
        result += missing * _DarkTintProtection;
    }
    return result;
}

float CTBakedOnlyRatio(float3 roomColor, float realEnergy)
{
    float bakedEnergy = max(CTLuminance(roomColor), 0.04);
    return bakedEnergy / (bakedEnergy + max(realEnergy, 0.0));
}

float CTMainShadowRamp(float visibility, float unshadowedLuma, float3 roomColor)
{
    float dominance = unshadowedLuma / (unshadowedLuma + max(CTLuminance(roomColor), 0.04));
    return lerp(1.0, saturate(visibility), dominance);
}

float3 CTLiftBakedRamp(float3 shaded, float3 unshaded, SCCustomData cd)
{
    float weight = _BakedRampLift * cd.bakedOnlyRatio *
        (1.0 - smoothstep(0.0, 0.35, CTLuminance(cd.bakedEnvColor)));
    float peak = CTPeak(shaded);
    float lifted = peak + max(CTPeak(unshaded) - peak, 0.0) * weight;
    // Scale the ramp RGB together. A fully black ramp has no hue to preserve.
    return peak > 1e-8 ? shaded * (lifted / peak) : unshaded * weight;
}

float3 CTLimitSHBand(float l0, float3 l1)
{
    l1 = CTIsFinite3(l1) ? l1 : 0.0;
    return l1 * min(1.0, l0 / max(length(l1), 1e-8));
}

float3 CTEvaluateSH(float3 l0, float3 l1r, float3 l1g, float3 l1b, float3 direction)
{
    // The directional term averages to zero over the sphere. Its amplitude is at most L0.
    return max(l0 + float3(dot(l1r, direction), dot(l1g, direction), dot(l1b, direction)), 0.0);
}

float3 CTProbeToWorkingColor(float3 color)
{
    #if defined(UNITY_COLORSPACE_GAMMA) && defined(CT_URP)
    return LinearToSRGB(color);
    #elif defined(UNITY_COLORSPACE_GAMMA)
    return LinearToGammaSpace(color);
    #else
    return color;
    #endif
}

// Only decode the constant and directional energy of Unity SH9 into the toon lobe.
// The z^2 DC term in unity_SHB restores the true constant part of unity_SHA.
float3 CTDecodeEnvironmentSH(SCShadingData sd, SCCustomData cd, SCVertexData vertex,
    float4 SHAr, float4 SHAg, float4 SHAb, float4 SHBr, float4 SHBg, float4 SHBb,
    out float3 roomColor, out float3 bakedDirection, out float3 bakedSpecularColor)
{
    float3 l0 = max(float3(SHAr.w, SHAg.w, SHAb.w) + float3(SHBr.z, SHBg.z, SHBb.z) / 3.0, 0.0);
    l0 = CTIsFinite3(l0) ? l0 : 0.0;
    float3 r = CTLimitSHBand(l0.r, SHAr.xyz);
    float3 g = CTLimitSHBand(l0.g, SHAg.xyz);
    float3 b = CTLimitSHBand(l0.b, SHAb.xyz);
    bakedDirection = r * 0.2126 + g * 0.7152 + b * 0.0722;
    float dirEnergy = length(bakedDirection);
    float3 direction = CTSafeNormalize(bakedDirection, 0.0);
    bakedSpecularColor = max(float3(dot(r, direction), dot(g, direction), dot(b, direction)), 0.0);

    // Keep the diffuse probe evaluation stable in mirrors. Retain the camera fill on the normal camera.
    float3 head = cd.isMirror ? sd.N : vertex.Head;
    float3 envHead = CTEvaluateSH(l0, r, g, b, head);
    float3 envB = CTEvaluateSH(l0, r, g, b, -head);
    float3 envBase = lerp(envHead, CTEvaluateSH(l0, r, g, b, sd.N), _BakedNormalBlend);
    roomColor = CTProbeToWorkingColor(l0);
    envB = CTProbeToWorkingColor(envB);
    envBase = CTProbeToWorkingColor(envBase);
    bakedSpecularColor = CTProbeToWorkingColor(bakedSpecularColor);
    bakedDirection = direction * min(dirEnergy, CTLuminance(l0));
    float ndl = dot(sd.N, direction);
    float fakerim = saturate((ndl - dot(head, direction) - 0.5) * 2.0) * saturate(ndl * 3.0);
    return envBase + saturate(envB - envBase) * (fakerim * fakerim * cd.screenrim * _BakedBacklightStrength);
}

float CTGGX(SCShadingData sd, SCVertexData vertex, float3 L)
{
    float3 N = sd.N_detail;
    float ndl = saturate(dot(N, L)) * sqrt(saturate(dot(sd.N, L)));
    if (ndl <= 0.0) return 0.0;
    float3 H = CTSafeNormalize(vertex.V + L, N);
    float ndv = abs(dot(N, vertex.V));
    // Keep the original anisotropic GGX shape, with bounded inputs/denominators.
    float2 roughness = max(sd.roughness, 0.025);
    float r2 = roughness.x * roughness.y;
    float roughnessMean = (roughness.x + roughness.y) * 0.5;
    float3 v = float3(dot(sd.T, H) * roughness.y, dot(sd.B, H) * roughness.x, saturate(dot(N, H)) * r2);
    float w = r2 / max(dot(v, v), 1e-8);
    float visibility = 0.5 / (1e-4 + ndv * roughnessMean + (roughnessMean + 2.0 * ndv * (1.0 - roughnessMean)) * ndl);
    float specular = visibility * r2 * w * w;
    if (SCIsGamma()) specular = sqrt(max(specular, 0.0));
    float grazing = 1.0 - saturate(dot(L, H));
    float fresnel = 0.04 + 0.96 * grazing * grazing * grazing * grazing * grazing;
    return specular * fresnel * ndl;
}

// Use incident energy before the ambient floor, albedo and legacy backlight.
// Only light on the exposed side of the silhouette contributes to its tint.
#ifdef OUTLINE
// Use the mesh normal before normal mapping. Weight each lamp separately,
// before their colors are mixed.
float3 CTStrokeIncident(SCVertexData vertex, float3 L, float3 color)
{
    float3 tangentLight = L - vertex.V * dot(vertex.V, L);
    float facing = dot(vertex.N, tangentLight);
    float threshold = lerp(0.68, -0.24, _OutlineSpread);
    float lit = smoothstep(threshold - 0.34, threshold + 0.34, facing);
    return max(color, 0.0) * lit;
}
#endif

void CTCollectContour(inout SCCustomData cd, SCVertexData vertex, float3 L, float3 color)
{
    #ifndef OUTLINE
    if (_CTScreenRimStrength > 0.0 && cd.screenrim > 0.0)
    {
        float3 n = dot(vertex.N,vertex.V) < 0 ? -vertex.N : vertex.N;
        float side = dot(n,L) - 0.55 * dot(vertex.V,L);
        float key = smoothstep(-0.08,0.78,side);
        float weight = lerp(1.0, key, _CTScreenRimDirection);
        cd.rimLight += max(color,0.0) * weight;
    }
    #endif
}

void CTApplyLightPhase(inout SCShadingData sd, inout SCCustomData cd, SCVertexData vertex, SCLightData light)
{
    __SC_PHASE_light__
}

void SCCalculateLight(inout SCLightData lightSum, inout SCShadingData sd, inout SCCustomData cd, SCVertexData vertex, SCLightData light)
{
    CTCollectContour(cd, vertex, light.direction, light.color);
    #ifdef OUTLINE
    // Reuse the contour accumulator in the outline passes. The attenuation
    // includes range, cookies and shadow visibility at this point.
    if (_OutlineDynamic > 0.0)
        cd.rimLight += CTStrokeIncident(vertex, light.direction, light.color);
    #endif
    CTApplyLightPhase(sd, cd, vertex, light);
    #ifndef OUTLINE
    [branch] if (_SkinTransmission > 0.0)
    {
        float thin = _SkinTransmissionMask == 0 ? 1.0 : saturate(sd.mask[min(_SkinTransmissionMask - 1u, 3u)]);
        float back = saturate(-dot(light.direction, vertex.V));
        float edge = 1.0 - saturate(abs(dot(sd.N, vertex.V)));
        float wrap = saturate(0.5 - 0.5 * dot(sd.N, light.direction));
        cd.transmission += light.color * _SkinTransmissionColor.rgb *
            (_SkinTransmission * thin * back * back * edge * wrap);
    }
    #endif
    float energy = CTLuminance(light.color);
    lightSum.direction += light.direction * energy;

    #ifdef UNITY_PASS_FORWARDADD
    light.color *= saturate(dot(sd.N, light.direction) * 0.5 + 0.5);
    #else
    if (light.useShadow || light.type != 1)
    {
        float facing = saturate(dot(light.direction, vertex.Head) + 0.25);
        float mix = (_BacklightRange - dot(sd.N, vertex.Head) + dot(sd.N, light.direction)) * _BacklightSharpness + 0.5;
        float rim = saturate(mix - (facing * 0.75 + 0.25)) * cd.screenrim * sd.mask[min(_BacklightMaskChannel, 3u)];
        // Keep the rim visible even when the main light is not dimmed.
        float rimPower = rim * rim;
        light.color *= lerp(1.0 + _BacklightRimBoost * rimPower, saturate(facing + rimPower), _BacklightDimming);
    }
    #endif

    lightSum.color += light.color;
}

void CTApplyBakedSpecular(inout SCShadingData sd, inout SCCustomData cd, SCVertexData vertex, float3 direction, float3 color)
{
    #ifdef OUTLINE
    if (_OutlineDynamic > 0.0 && dot(direction,direction) > 1e-8)
        cd.rimLight += CTStrokeIncident(vertex, CTSafeNormalize(direction,0.0), color * cd.bakedOnlyRatio);
    #else
    if (dot(direction,direction) > 1e-8)
        CTCollectContour(cd, vertex, CTSafeNormalize(direction,0.0), color * cd.bakedOnlyRatio);
    float scale = _BakedSpecularScale * cd.bakedOnlyRatio;
    [branch] if (scale > 0.001 && dot(direction, direction) > 1e-8)
    {
        SCLightData light = (SCLightData)0;
        light.direction = CTSafeNormalize(direction, 0.0);
        light.color = color * scale;
        light.type = 1;
        CTApplyLightPhase(sd, cd, vertex, light);
    }
    #endif
}
