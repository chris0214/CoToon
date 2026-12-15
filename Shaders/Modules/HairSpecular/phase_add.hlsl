// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
[branch] if (_HairSpecularGradientIndex >= 0 || _HairPrimaryStrength > 0.0 || _HairSecondaryStrength > 0.0)
{
    half aniso = dot(vertex.B, CTSafeNormalize(sd.L * 0.5 + vertex.Head * 0.3 + vertex.N - headBone.up * dot(vertex.N, headBone.up), vertex.N));
    half3 anisoRamp = 0;
    [branch] if (_HairSpecularGradientIndex >= 0)
        anisoRamp = SCSampleClamp(sd.gradientsTexture, float2(aniso * 0.5 + 0.5, 0.5), _HairSpecularGradientIndex).rgb;
    float aa = min(0.12, fwidth(aniso) * 0.5);
    float primary = 1.0 - smoothstep(0.0, max(_HairPrimaryWidth, 0.01) + aa, abs(aniso));
    float secondary = 1.0 - smoothstep(0.0, max(_HairSecondaryWidth, 0.01) + aa, abs(aniso - _HairSecondaryOffset));
    anisoRamp += _HairPrimaryStrength * primary + _HairSecondaryColor.rgb * (_HairSecondaryStrength * secondary);
    half hairSpecularMask = SCRemap(sd.mask[min(_HairSpecularMaskChannel, 3u)], _HairSpecularMaskRemap);
    sd.add += sd.shadow * hairSpecularMask * lerp(anisoRamp, sd.albedoAlpha.rgb * anisoRamp, _HairSpecularMultiplyAlbedo);
}
