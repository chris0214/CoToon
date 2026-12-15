SC_uint(_ShadeMode, 0, [SCEnum(Legacy, 0, Procedural, 1, Enhanced Ramp, 2)], "Shade Mode", "")
SC_Box
SC_int(_ShadeGradientIndex, -1, [SCGradientSelect], "__GradientIndex", "")
SC_float4(_ShadeGradientRange, (0,1,0,0), [SCMinMax(0,1)], "__Range", "")
SC_BoxEnd

SC_Box
SC_float(_ShadeShift, 0, [SCRange(_1,1)], "Shade Shift", "")
SC_float(_ShadeSoftness, 0.5, [SCRange(0,1)], "Shade Softness", "")
SC_float(_ShadeContrast, 1, [SCRange(0,2)], "Shade Contrast", "")
SC_color(_ShadeShadowTint, (1,1,1,1), [], "Shade Tint", "")
SC_float(_ShadeDetailNormal, 1, [SCRange(0,1)], "Shade Detail Normal", "")
SC_float(_ShadeOverlapProtection, 0, [SCRange(0,1)], "Shade Overlap Protection", "")
SC_BoxEnd

SC_Box
SC_float(_ShadeTermStrength, 0, [SCRange(0,1)], "Terminator Strength", "")
SC_float(_ShadeTermWidth, 0.1, [SCRange(0.01,0.5)], "Terminator Width", "")
SC_color(_ShadeTermColor, (1,0.32,0.14,1), [], "Terminator Color", "")
SC_BoxEnd

SC_Box
SC_uint(_SDFType, 0, [SCEnum(__Disable, 0, SDF, 1, ShadeOffset, 2, MirroredSDF, 3)], "SDF Type", "")
SC_Texture2D(_SDFMap, "white", [], "SDF Map", "")
SC_float(_SDFBlendVertical, 0, [SCRange(0,1)], "Blend Vertical Light Vector", "")
SC_uint(_SDFFlipX, 0, [SCToggle], "Flip SDF Horizontally", "")
SC_float(_SDFThresholdOffset, 0, [SCRange(-0.5,0.5)], "SDF Threshold Offset", "")
SC_float(_SDFSoftness, 0.04, [SCRange(0.005,0.25)], "SDF Edge Softness", "")
SC_float(_SDFHeadYawOffset, 0, [SCRange(-180,180)], "SDF Head Yaw Offset", "")
SC_BoxEnd

SC_Box
SC_float(_ShadeChromaPurify, 0.25, [SCRange(0,1)], "Shadow Chroma", "")
SC_float(_ShadeHue, 0, [SCRange(_60,60)], "Shadow Hue", "")
SC_float(_ShadeEnvTint, 0.30, [SCRange(0,1)], "Shadow Baked Tint", "")
SC_BoxEnd
