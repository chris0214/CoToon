#if (defined(UNITY_PASS_FORWARDBASE) || defined(CT_URP)) && !defined(OUTLINE)
if (_Enable)
{
    float mask = saturate(SCRemap(sd.mask[min(_SheenMaskChannel, 3u)], _SheenMaskRemap));
    float facing = saturate(abs(dot(sd.N_detail, vertex.V)));
    float grazing = saturate(1.0 - facing * facing);
    float sheen = pow(grazing, rcp(max(2.0 * _SheenRoughness, 0.1))) * (1.0 - facing) * 0.35;
    float roomLuma = CTLuminance(cd.bakedEnvColor);
    float3 roomTint = clamp(cd.bakedEnvColor / max(roomLuma, 1e-4), 0.7, 1.3);
    float tintWeight = _SheenEnvTint * smoothstep(0.0, 0.03, roomLuma);
    sd.add += _SheenColor.rgb * lerp(1.0, roomTint, tintWeight) * (sheen * mask * _SheenStrength);
}
#endif
