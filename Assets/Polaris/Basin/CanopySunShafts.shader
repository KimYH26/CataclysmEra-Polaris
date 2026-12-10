Shader "Polaris/CanopySunShafts"
{
    Properties
    {
        _Tint ("Sun haze", Color) = (1,0.88,0.66,0.085)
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
                half3 profile : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, float4 shape : TEXCOORD0)
            {
                float3 center = TransformObjectToWorld(positionOS);
                // All four corners share the same distance to the beam axis.
                float3 side = cross(_ToSun.xyz, GetCameraPositionWS() - center);
                float distanceToAxis = length(side);
                float fade = smoothstep(1.1, 4.5, distanceToAxis)
                           * (1.0 - smoothstep(16.0, 32.0, distanceToAxis));
                float radius = shape.z * lerp(1.0, 0.68, shape.y);
                // Collapse invisible ribbons before rasterization, even when looking along one.
                float offset = fade > 0 ? shape.x * radius / max(distanceToAxis, 0.001) : 0;
                Varyings o;
                o.positionCS = TransformWorldToHClip(center + side * offset);
                o.profile = half3(shape.xy, shape.w * fade);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half x = i.profile.x;
                half t = i.profile.y;
                // A soft veil and two narrower streaks, all in one untextured pass.
                half veil = saturate(1.0h - abs(x));
                half core = saturate(1.0h - abs(x + 0.19h) * 3.2h);
                half glint = saturate(1.0h - abs(x - 0.34h) * 7.5h);
                half lanes = 0.55h*veil*veil + 0.65h*core*core + 0.42h*glint*glint;
                half ends = smoothstep(0.0h, 0.18h, t) * (1.0h - smoothstep(0.72h, 1.0h, t));
                half light = lanes * ends * (0.86h + 1.24h*t) * i.profile.z;
                return half4(_Tint.rgb * (_Tint.a * light), 0);
            }
            ENDHLSL
        }
    }
}
