// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
#ifndef UNITY_PASS_FORWARDADD
{
    half3 newColor = _LightBoostAsEmission ? max(sd.lightColor, _LightBoost) : max(sd.lightColor, saturate(sd.lightColor * _LightBoost));
    half lightBoostMask = SCRemap(sd.mask[min(_LightBoostMaskChannel, 3u)], _LightBoostMaskRemap);
    sd.lightColor = lerp(sd.lightColor, newColor, lightBoostMask);
}
#endif
