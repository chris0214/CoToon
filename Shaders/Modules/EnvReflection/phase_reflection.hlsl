#if (defined(UNITY_PASS_FORWARDBASE) || defined(CT_URP)) && !defined(OUTLINE)
if (_Enable)
{
    float mask = saturate(SCRemap(sd.mask[min(_EnvReflMaskChannel, 3u)], _EnvReflMaskRemap));
    float weight = mask * _EnvReflStrength;
    if (weight > 0.0)
    {
        float3 reflection = reflect(-vertex.V, sd.N_detail);
        if (unity_SpecCube0_ProbePosition.w > 0.0)
        {
            float3 rayOrigin = vertex.position;
            float3 boxCenter = unity_SpecCube0_ProbePosition.xyz;
            float3 signedRay = lerp(-1.0, 1.0, step(0.0, reflection)) * max(abs(reflection), 1e-5);
            float3 hitPlanes = lerp(unity_SpecCube0_BoxMin.xyz, unity_SpecCube0_BoxMax.xyz, step(0.0, reflection));
            float3 hitDistances = (hitPlanes - rayOrigin) / signedRay;
            float hit = min(hitDistances.x, min(hitDistances.y, hitDistances.z));
            if (hit > 0.0) reflection = CTSafeNormalize(rayOrigin + reflection * hit - boxCenter, reflection);
        }
        float roughness = saturate((sd.roughness.x + sd.roughness.y) * 0.5 * _EnvReflRoughnessScale);
        float mip = roughness * (1.7 - 0.7 * roughness) * 6.0;
        #ifdef CT_URP
        float4 encoded = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflection, mip);
        float3 probe = DecodeHDREnvironment(encoded, unity_SpecCube0_HDR);
        #else
        float4 encoded = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflection, mip);
        float3 probe = DecodeHDR(encoded, unity_SpecCube0_HDR);
        #endif
        float3 f0 = lerp(0.04, sd.albedoAlpha.rgb, _EnvReflMetallic);
        float grazing = 1.0 - saturate(dot(sd.N_detail, vertex.V));
        float3 fresnel = f0 + (1.0 - f0) * (grazing * grazing * grazing * grazing * grazing);
        sd.postadd += CTSoftShoulderColor(probe * _EnvReflColor.rgb * fresnel * weight, _LightMaxLimit);
    }
}
#endif
