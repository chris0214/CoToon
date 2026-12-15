SC_uint(_Enable, 0, [SCInHeader][SCToggle][SCConstValue(1,pixel)], "", "")
SC_color(_SheenColor, (1,0.92,0.84,1), [], "__Color", "")
SC_float(_SheenStrength, 0.35, [SCRange(0,2)], "__Strength", "")
SC_float(_SheenRoughness, 0.5, [SCRange(0.05,1.0)], "Sheen Roughness", "")
SC_float(_SheenEnvTint, 0.5, [SCRange(0,1)], "Baked Environment Tint", "")
SC_Foldout(SimpleFoldout)
SC_uint(_SheenMaskChannel, 3, [SCInHeader][SCMaskChannel], "__MaskChannel", "")
SC_float4(_SheenMaskRemap, (1,0,0,0), [SCRemap], "__Remap", "")
SC_FoldoutEnd
