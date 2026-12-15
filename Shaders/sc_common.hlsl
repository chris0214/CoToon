// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
struct SCCustomData
{
    half screenrim;
    float3 rimLight;
    half bakedOnlyRatio;
    half3 bakedEnvColor;
    half3 ltcgiDiffuse;
    half3 ltcgiSpecular;
    half3 vertexLightDiffuse;
    half3 vertexLightSpec;
    float castOcclusion;
    float castEdge;
    float3 transmission;
    float3 emission;
#ifdef UNIVERSAL_PIPELINE_CORE_INCLUDED
    float mainShadowVisibility;
    float mainLightUnshadowedLuma;
#endif
    bool isMirror;
};

void SCVertexMorph(inout SCVertexData vertex, SCPositionAndDirection camera, SCPositionAndDirection head, SCPositionAndDirection headBone)
{
    __SC_PHASE_morph__
}

void SCVertexPost(inout SCVertexData vertex, SCPositionAndDirection camera, SCPositionAndDirection head, SCPositionAndDirection headBone, float3 L = 0)
{
    #ifdef OUTLINE
    float3 outlineN = vertex.color.rgb * 2.0 - 1.0;
    if (!_OutlineWidth || (_OutlineFromVertexColor && dot(outlineN, outlineN) < 1e-6))
    {
        vertex.position = 0.0/0.0;
        return;
    }
    outlineN = _OutlineFromVertexColor ? mul(outlineN, vertex.TBN) : vertex.N;
    float offset = _OutlineFromVertexColor ? _OutlineZOffset * vertex.color.a : _OutlineZOffset;
    // Use the shared headset distance and taper the outline past its mid-range width.
    float distanceScale = lerp(0.8, 1.35, smoothstep(0.25, 2.5, vertex.headDepth));
    distanceScale *= lerp(1.0, 0.45, smoothstep(3.0, 12.0, vertex.headDepth));
    float width = _OutlineWidth * 0.01 * lerp(1.0, distanceScale, _OutlineDistanceAdaptive);
    // Suppress camera-facing expansion of inner surfaces (mouth, lashes).
    // Keep lateral expansion, so the visible silhouette retains its width.
    offset += width * _OutlineDynamic * (0.2 + saturate(dot(outlineN, vertex.V)));
    vertex.position += outlineN * width - vertex.V * offset;
    #endif

    __SC_PHASE_postvertex__

    float bias = _CTShadowBias;
    #if defined(UNIVERSAL_PIPELINE_CORE_INCLUDED)
    bias *= 0.5;
    #endif
    //bias *= saturate(vertex.position.y + 0.3);
    #if defined(SHADOWS_DEPTH)
        if(UNITY_MATRIX_P._m33 == 0.0) bias = 0;
    #endif
    vertex.position -= L * bias;
}

bool CTCanDitherClip()
{
    bool valid = false;
    [branch] if (_CTUseDither != 0)
    {
        uint width = 0, height = 0;
        _CTDitherTex.GetDimensions(width, height);
        [branch] if (width >= 4u && height >= 4u)
        {
            float4 red = float4(_CTDitherTex[uint2(0, 0)].r, _CTDitherTex[uint2(1, 0)].r,
                                _CTDitherTex[uint2(0, 1)].r, _CTDitherTex[uint2(1, 1)].r);
            valid = max(max(red.x, red.y), max(red.z, red.w)) > 0.0 &&
                    min(min(red.x, red.y), min(red.z, red.w)) < 0.99;
        }
    }
    return valid;
}

void CTDitherClip(float alpha, float2 position)
{
    clip(alpha - (_CTDitherTex[uint2(position) % 4].r * 255.0 + 1.0) / 17.0);
}

half CTCutoutAlpha(half alpha, float2 position)
{
    if (CTCanDitherClip()) CTDitherClip(alpha, position);
    else if (_CTUseDither != 0) clip(alpha - _Cutoff);
    else
    {
        alpha = saturate((alpha - _Cutoff) / max(fwidth(alpha), 0.0001) + 0.5);
        if (alpha == 0) discard;
    }
    return alpha;
}

void SCPixelClip(v2f i, bool isFront, float bitangentDir)
{
    SCPositionAndDirection camera = SCGetCameraData();
    SCPositionAndDirection head = SCGetHeadData();
    SCPositionAndDirection headBone = SCGetHeadBoneData();
    SCVertexData vertex = FromPixelInput(i, camera, head, headBone, bitangentDir, isFront);
    vertex.shadowOffset = _CTShadowBias;
    SCCustomData cd = (SCCustomData)0;

    // Main Texture
    SCShadingData sd;
    sd.L = 0;
    sd.lightColor = 0;
    sd.shadow = 1;
    sd.add = 0;
    sd.postadd = 0;
    sd.uv = vertex.uv[0].xy;
    sd.albedoAlpha = SCSample(_BaseTexture, sampler_BaseTexture, sd.uv);
    sd.mask = SCSample(_SharedMask, sampler_BaseTexture, sd.uv);
    sd.roughness = _Roughness;
    sd.normalMapWithRoughness = _NormalMapWithRoughness;
    sd.N = half3(0,0,1);
    sd.N_detail = half3(0,0,1);
    sd.T = vertex.T;
    sd.B = vertex.B;
    sd.col = sd.albedoAlpha;
    sd.maskTexture = _SharedMask;
    sd.gradientsTexture = _SharedGradients;

    __SC_PHASE_base__

    sd.albedoAlpha = saturate(sd.albedoAlpha);

    sd.col = sd.albedoAlpha;

    #ifdef CT_FUR
    sd.col.a = saturate((SCSampleRepeat(_FurNoiseMask, sd.uv * _FurNoiseTiling).r - i.customV2f.furVector.z * abs(i.customV2f.furVector.z)) * 3);
    if (sd.col.a < 1) discard;
    #else
    if (_RenderingMode == 0)
    {
        sd.col.a = 1;
    }
    else if (_RenderingMode == 1)
    {
        sd.col.a = CTCutoutAlpha(sd.col.a, i.pos.xy);
    }
    else if (_RenderingMode == 2)
    {
        clip(sd.col.a - _Cutoff);
        if (CTCanDitherClip()) CTDitherClip(sd.col.a, i.pos.xy);
    }
    #endif
}

#ifdef CT_FUR
void SCCustomV2FFunc(inout v2f o, SCVertexData vertex, SCPositionAndDirection camera, SCPositionAndDirection head, SCPositionAndDirection headBone)
{
    SCCustomV2F customV2f = (SCCustomV2F)0;
    customV2f.furVector = vertex.T * _FurVector.x + vertex.B * _FurVector.y + vertex.N * _FurVector.z;
    o.customV2f = customV2f;
}
#endif
