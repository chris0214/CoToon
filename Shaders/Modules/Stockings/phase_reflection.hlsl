#if (defined(UNITY_PASS_FORWARDBASE) || defined(CT_URP)) && !defined(OUTLINE)
if (_Enable && _StockingsGradientIndex >= 0)
{
    uint width = 0, height = 0, elements = 0;
    sd.gradientsTexture.GetDimensions(width, height, elements);
    if (_StockingsGradientIndex < (int)elements)
    {
        float mask = saturate(SCRemap(sd.mask[min(_StockingsMaskChannel, 3u)], _StockingsMaskRemap));
        float facing = pow(saturate(abs(dot(sd.N, vertex.V))), max(_StockingsPower, 0.1));
        float3 fabric = SCSampleClamp(sd.gradientsTexture, float2(facing, 0.5), _StockingsGradientIndex).rgb;
        sd.col.rgb *= lerp(1.0, fabric, mask * _StockingsStrength);

        float grazing = 1.0 - saturate(abs(dot(sd.N_detail, vertex.V)));
        sd.add += fabric * (grazing * grazing * mask * _StockingsSpecStrength * lerp(0.25, 1.0, sd.shadow));
    }
}
#endif
