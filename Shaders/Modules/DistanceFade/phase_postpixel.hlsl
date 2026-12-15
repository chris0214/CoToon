// Adapted from lilxyzw/NonToon. See THIRD_PARTY_NOTICES.md.
{
    float depth = vertex.headDepth;
    half distFade = saturate((depth - _DistanceFade.x) / max(_DistanceFade.y - _DistanceFade.x, 1e-5));
    sd.col.rgb = lerp(sd.col.rgb, 0, _DistanceFadeStrength - distFade * _DistanceFadeStrength);
}
