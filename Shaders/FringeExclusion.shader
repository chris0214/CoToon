Shader "Cotoon/Fringe Exclusion"
{
    Properties
    {
        [MainTexture] _MainTex ("Exclude mask (R) / 免刘海投影区域", 2D) = "black" {}
        [NoScaleOffset] _CTScleraMask ("Sclera mask (R) / 眼白遮罩", 2D) = "black" {}
        _Cutoff ("Threshold / 阈值", Range(0,1)) = 0.01
        [Enum(Bit0,1,Bit1,2,Bit2,4,Bit3,8,Bit4,16,Bit5,32)]
        _FaceBit ("Face stencil bit / 脸部模板位", Int) = 8
    }

    SubShader
    {
        // Draw on the receiving mesh, after the face (2455) and before the hair overlay (2499).
        Tags { "Queue"="Geometry+456" "IgnoreProjector"="True" }
        Pass
        {
            Name "FRINGE_EXCLUSION"
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            // Allow depth rounding between the lit vertex path and this pass.
            // Stencil still requires a visible receiver at this pixel.
            ZTest LEqual
            Offset -0.05, -3
            Cull Back
            Stencil
            {
                Ref [_FaceBit]
                ReadMask [_FaceBit]
                WriteMask [_FaceBit]
                Comp Equal
                Pass Zero
            }
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex, _CTScleraMask;
            float4 _MainTex_ST;
            float _Cutoff;

            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                UNITY_INITIALIZE_OUTPUT(Varyings,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.pos = UnityWorldToClipPos(world);
                o.uv = float4(TRANSFORM_TEX(v.uv,_MainTex), v.uv);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float mask = max(tex2D(_MainTex,i.uv.xy).r, tex2D(_CTScleraMask,i.uv.zw).r);
                clip(mask - max(_Cutoff,0.0001));
                return 0;
            }
            ENDCG
        }
    }
    Fallback Off
}
