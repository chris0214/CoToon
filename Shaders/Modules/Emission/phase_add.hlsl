#if (defined(UNITY_PASS_FORWARDBASE) || defined(CT_URP)) && !defined(OUTLINE)
if (_Enable)
{
    float2 uv = vertex.uv[min(_EmissionUV, 3u)].xy * _EmissionMap_ST.xy + _EmissionMap_ST.zw;
    uv += _EmissionScroll.xy * _Time.y;
    float pulse = 1.0;
    if (_EmissionScroll.z > 0.0)
        pulse = lerp(saturate(_EmissionScroll.w), 1.0, 0.5 + 0.5 * cos(frac(_Time.y * _EmissionScroll.z) * 6.2831853));

    float audio = 1.0;
    [branch] if (_EmissionAudioLink > 0.0)
    {
        uint width, height;
        _AudioTexture.GetDimensions(width, height);
        [branch] if (width >= 16u && height >= 4u)
        {
            float2 audioUV = float2(0.5, min(_EmissionAudioBand, 3u) + 0.5) / float2(width, height);
            float level = _AudioTexture.SampleLevel(sampler_linear_clamp, audioUV, 0.0).r;
            audio = lerp(1.0, saturate(level), _EmissionAudioLink);
        }
    }

    float mask = 1.0;
    if (_EmissionUseSharedMask)
        mask = saturate(SCRemap(sd.mask[min(_EmissionMaskChannel, 3u)], _EmissionMaskRemap));
    float3 emission = SCSampleRepeat(_EmissionMap, uv).rgb * _EmissionColor.rgb;
    float3 radiance = emission * (_EmissionIntensity * mask * pulse * audio);
    if (_HighlightProtection > 0.0) cd.emission += radiance;
    else sd.postadd += radiance;
}
#endif
