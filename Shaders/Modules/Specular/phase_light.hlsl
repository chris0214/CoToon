// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
#ifndef OUTLINE
if (CTPeak(_SpecularColor.rgb) > 0.0 && CTPeak(light.color) > 0.0)
{
    float mask = saturate(SCRemap(sd.mask[min(_SpecularMaskChannel, 3u)], _SpecularMaskRemap));
    if (mask > 0.0)
    {
        float3 tint = _SpecularColor.rgb * lerp(1.0, sd.albedoAlpha.rgb, _SpecularMultiplyAlbedo);
        #ifdef UNITY_PASS_FORWARDADD
        float specLimit = _AddLightLimit;
        #else
        float specLimit = light.type == 2 ? _AddLightLimit : _LightMaxLimit;
        #endif
        sd.postadd += CTSoftShoulderColor(light.color * tint * (mask * CTGGX(sd, vertex, light.direction)), specLimit);
    }
}
#endif
