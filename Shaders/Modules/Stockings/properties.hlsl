SC_uint(_Enable, 0, [SCInHeader][SCToggle][SCConstValue(1,pixel)], "", "")
SC_int(_StockingsGradientIndex, -1, [SCGradientSelect], "__GradientIndex", "")
SC_float(_StockingsPower, 1.5, [SCRange(0.1,6)], "Gradient Power", "")
SC_float(_StockingsStrength, 1.0, [SCRange(0,1)], "Fabric Coverage", "")
SC_float(_StockingsSpecStrength, 0.15, [SCRange(0,1)], "Fabric Glint", "")
SC_Foldout(SimpleFoldout)
SC_uint(_StockingsMaskChannel, 3, [SCInHeader][SCMaskChannel], "__MaskChannel", "")
SC_float4(_StockingsMaskRemap, (1,0,0,0), [SCRemap], "__Remap", "")
SC_FoldoutEnd
