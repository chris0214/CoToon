SC_uint(_Enable, 0, [SCInHeader][SCToggle][SCConstValue(1,pixel)], "", "")
SC_float(_EnvReflStrength, 0.5, [SCRange(0,2)], "__Strength", "")
SC_float(_EnvReflMetallic, 0.0, [SCRange(0,1)], "Metallic", "")
SC_float(_EnvReflRoughnessScale, 1.0, [SCRange(0.1,2.0)], "Roughness Scale", "")
SC_color(_EnvReflColor, (1,1,1,1), [], "__Color", "")
SC_Foldout(SimpleFoldout)
SC_uint(_EnvReflMaskChannel, 3, [SCInHeader][SCMaskChannel], "__MaskChannel", "")
SC_float4(_EnvReflMaskRemap, (1,0,0,0), [SCRemap], "__Remap", "")
SC_FoldoutEnd
