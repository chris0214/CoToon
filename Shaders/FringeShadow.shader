Shader "Cotoon/Fringe Shadow"
{
    Properties
    {
        [MainTexture] _MainTex ("Hair alpha / 头发透明度", 2D) = "white" {}
        _Cutoff ("Alpha cutoff / 裁切阈值", Range(0,1)) = 0.5
        _ShadowMask ("Caster mask (R) / 刘海范围", 2D) = "white" {}
        _ShadowTint ("Shadow tint / 阴影颜色", Color) = (0.51,0.42,0.62,1)
        _Strength ("Strength / 投影强度", Range(0,1)) = 0.38
        _Horizontal ("Side shift (mm) / 横向偏移", Range(0,35)) = 14
        _Vertical ("Down shift (mm) / 下移距离", Range(0,35)) = 12
        _LightFollow ("Light following / 光向跟随", Range(0,1)) = 0.85
        _Overlap ("Real shadow protection / 重叠保护", Range(0,1)) = 0.85
        [Enum(Bit0,1,Bit1,2,Bit2,4,Bit3,8,Bit4,16,Bit5,32)]
        _FaceBit ("Face stencil bit / 脸部模板位", Int) = 8
    }

    SubShader
    {
        // Stay in the opaque queue to sample the receiver's screen shadow.
        // This overlay has no ShadowCaster pass or fallback of its own.
        Tags { "Queue"="Geometry+499" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        Pass
        {
            Name "FRINGE_SHADOW"
            Tags { "LightMode"="ForwardBase" }
            // Consume just the receiver bit after the first successful fragment.
            // Overlapping strips cannot multiply the shadow a second time.
            Stencil
            {
                Ref [_FaceBit]
                ReadMask [_FaceBit]
                WriteMask [_FaceBit]
                Comp Equal
                Pass Zero
            }
            Cull Back
            ZTest LEqual
            ZWrite Off
            ColorMask RGB
            Blend DstColor Zero

            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex, _ShadowMask;
            float4 _MainTex_ST, _ShadowMask_ST, _ShadowTint;
            float _Strength, _Horizontal, _Vertical, _LightFollow, _Cutoff, _Overlap;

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
                float2 energy : TEXCOORD1;
                SHADOW_COORDS(2)
                UNITY_FOG_COORDS(3)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float luma(float3 c) { return max(dot(c,float3(0.2126,0.7152,0.0722)),0); }

            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                UNITY_INITIALIZE_OUTPUT(Varyings,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = mul(unity_ObjectToWorld,v.vertex).xyz;
                float direct = luma(_LightColor0.rgb);
                float3 direction = _WorldSpaceLightPos0.xyz * direct;
                float3 probe = unity_SHAr.xyz * 0.2126 + unity_SHAg.xyz * 0.7152 + unity_SHAb.xyz * 0.0722;
                float ambient = luma(float3(unity_SHAr.w,unity_SHAg.w,unity_SHAb.w));
                direction += probe;
                float energy = direct + min(length(probe),ambient);
                #ifdef VERTEXLIGHT_ON
                    [unroll] for (int k=0;k<4;k++)
                    {
                        float3 ray = float3(unity_4LightPosX0[k],unity_4LightPosY0[k],unity_4LightPosZ0[k])-world;
                        float d2 = max(dot(ray,ray),1e-6);
                        float d = d2*unity_4LightAtten0[k];
                        float weight = luma(unity_LightColor[k].rgb)*saturate(1-d/25)/(1+d);
                        direction += ray * (weight*rsqrt(d2));
                        energy += weight;
                    }
                #endif
                // A weak or cancelling light field returns continuously to a short downwards shadow.
                direction *= rsqrt(max(dot(direction,direction),0.0025));
                float3 view = normalize(UnityWorldSpaceViewDir(world));
                float front = smoothstep(-0.6,0.25,dot(view,direction));
                float pitch = 1.0-0.75*smoothstep(0.28,0.92,abs(view.y));
                float3 shift = -direction * (_Horizontal*_LightFollow);
                shift.y = -_Vertical * lerp(0.68,clamp(direction.y+0.32,-0.4,1.0),_LightFollow) * pitch;
                // Keep depth at the hair surface. Only move the projected footprint.
                shift -= view * dot(shift,view);
                o.pos = UnityWorldToClipPos(world + shift*0.001);
                o.energy.x = smoothstep(0.008,0.28,energy + ambient*0.3) * lerp(0.25,1.0,front);
                o.energy.y = direct / max(energy,0.001);
                o.uv = float4(TRANSFORM_TEX(v.uv,_MainTex),TRANSFORM_TEX(v.uv,_ShadowMask));
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float alpha = tex2D(_MainTex,i.uv.xy).a;
                float mask = tex2D(_ShadowMask,i.uv.zw).r;
                clip(alpha - max(_Cutoff,0.001));
                float visibility = SHADOW_ATTENUATION(i);
                float amount = mask * _Strength * i.energy.x * lerp(1.0,visibility,_Overlap*i.energy.y);
                clip(amount-0.0001);
                half4 result = half4(lerp(1.0,saturate(_ShadowTint.rgb),saturate(amount)),1);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,result,half4(1,1,1,1));
                return result;
            }
            ENDCG
        }
    }
    Fallback Off
}
