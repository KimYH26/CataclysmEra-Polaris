Shader "Polaris/SunlitDust"
{
    Properties
    {
        _Tint ("Dust glow", Color) = (1,0.91,0.71,0.72)
        [HideInInspector] _ToSun ("Direction", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ToSun;
                half4 _Tint;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 mote : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, float4 shape : TEXCOORD0, float4 seed : COLOR)
            {
                Varyings o;
                float3 center = TransformObjectToWorld(positionOS);
                float3 eye = GetCameraPositionWS() - center;
                float3 axis = _ToSun.xyz;
                float3 side = cross(axis, eye);
                float d2 = dot(eye, eye);
                float lateral2 = dot(side, side);
                // Skip animation and collapse all four corners outside the visible range.
                if (d2 >= 18.0*18.0 || lateral2 <= 1.1*1.1)
                {
                    o.positionCS = float4(0,0,0,1);
                    o.mote = 0;
                    return o;
                }

                float fade = smoothstep(1.1,4.5,sqrt(lateral2)) * (1.0-smoothstep(10.0,18.0,sqrt(d2)));
                float3 right = normalize(cross(axis, abs(axis.y)<0.95 ? float3(0,1,0) : float3(1,0,0)));
                float3 up = cross(right,axis);
                float s,c;
                sincos(shape.w + _Time.y * (0.32 + 0.48*seed.x),s,c);
                float2 drift = seed.xy - 0.5 + float2(0.09*s,0.065*c);
                center += shape.z * (right*drift.x + up*drift.y) + axis*(0.14*c);
                float4 clip = TransformWorldToHClip(center);

                // Keep tiny specks stable at a distance by spreading their light over
                // a minimum pixel footprint. Limit the size when walking past a beam.
                float radius = lerp(0.012,0.030,seed.z*seed.z);
                // Render targets can flip the projection vertically. Size is unsigned.
                float pixels = radius * abs(UNITY_MATRIX_P._m11) * _ScaledScreenParams.y * 0.5 / max(clip.w,0.01);
                float footprint = clamp(pixels,1.35,3.2);
                float coverage = saturate(pixels/footprint);
                clip.xy += shape.xy * (2.0*footprint*clip.w) / _ScaledScreenParams.xy;
                o.positionCS = clip;
                o.mote = half3(shape.xy,fade * seed.w * (0.72+0.28*s) * coverage*coverage);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half glow = saturate(1.0h-dot(i.mote.xy,i.mote.xy));
                return half4(_Tint.rgb * (_Tint.a * i.mote.z * glow * glow),0);
            }
            ENDHLSL
        }
    }
}
