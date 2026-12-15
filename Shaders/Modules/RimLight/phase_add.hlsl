// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
{
    float3 rimDirection = CTSafeNormalize(vertex.Head - sd.L * 0.25, vertex.Head);
    half rimFlat = saturate(1.0 - dot(sd.N, rimDirection));
    half rimDetail = saturate(1.0 - dot(sd.N_detail, rimDirection));
    half rim = saturate((rimFlat - _RimLightRange.x) / max(_RimLightRange.y - _RimLightRange.x, 1e-5));
    rimDetail = saturate(rimDetail + saturate(rim * 10 - 9));
    rim *= rimDetail;
    if (!SCIsGamma()) rim *= rim;
    if (_RimUseScreenDepth) rim = lerp(rim, cd.screenrim, _RimScreenDepthMix);
    half rimLightMask = SCRemap(sd.mask[min(_RimLightMaskChannel, 3u)], _RimLightMaskRemap);
    sd.add += rim * sd.shadow * rimLightMask * lerp(_RimLightColor.rgb, sd.albedoAlpha.rgb * _RimLightColor.rgb, _RimLightMultiplyAlbedo);
}
