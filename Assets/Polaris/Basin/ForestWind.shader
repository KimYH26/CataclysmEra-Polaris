Shader "Polaris/ForestWind"
{
    Properties
    {
        [MainTexture] _BaseMap ("Forest palette", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _Smoothness ("Smoothness", Range(0,1)) = 0.06
        [HideInInspector] _Metallic ("Metallic", Float) = 0
        [HideInInspector] _Surface ("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex WindVertex
            #pragma fragment ForestFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            // Smooth triangle waves need no noise texture or trigonometry.
            float3 Breeze(float3 cycles)
            {
                float3 x = abs(frac(cycles)*2.0-1.0);
                return x*x*(3.0-2.0*x)*2.0-1.0;
            }

            Varyings WindVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float travel = input.texcoord.y;
                input.texcoord.y = 0.5;
                float3 p = TransformObjectToWorld(input.positionOS.xyz);
                float2 delta = p.xz - GetCameraPositionWS().xz;
                float distanceSq = dot(delta,delta);
                if (travel != 0 && distanceSq < 42.0*42.0)
                {
                    float fade = 1.0-smoothstep(18.0*18.0,42.0*42.0,distanceSq);
                    float ground = travel < 0 ? 1.0 : 0.0;
                    // A broad gust travels through neighbouring plants. Height delays
                    // the response, while short ripples move individual fronds faster.
                    float along = dot(p.xz,float2(0.83,0.55));
                    float3 phase = float3(along*0.044+p.y*0.008,
                        along*0.095-p.z*0.032+p.y*0.017,
                        dot(p,float3(0.29,0.14,-0.21)));
                    float3 wave = Breeze(phase-_Time.y*float3(0.15,0.34,0.57+0.34*ground));
                    float gust = 0.64 + 0.29*wave.x;
                    float sway = 0.24 + 0.38*wave.x + gust*(0.43*wave.y+(0.13+0.15*ground)*wave.z);
                    float3 shift = float3(sway, -0.10*sway + 0.07*wave.z, 0.55*sway+0.19*wave.y);
                    input.positionOS.xyz += TransformWorldToObjectDir(shift*abs(travel)*fade,false);
                }
                return LitPassVertex(input);
            }

            void ForestFragment(Varyings input, out half4 color : SV_Target)
            {
                LitPassFragment(input, color);
                #if defined(_ADDITIONAL_LIGHTS)
                // Roll off the brightest nearby leaves before the low-cost LDR
                // target clips individual channels. Preserve the original hue.
                if (GetAdditionalLightsCount() > 0)
                {
                    half peak = max(color.r, max(color.g, color.b));
                    half excess = max(peak - 0.42h, 0.0h);
                    half mapped = 0.42h + excess / (1.0h + 2.0h * excess);
                    color.rgb *= min(1.0h, mapped / max(peak, 0.001h));
                }
                #endif
            }
            ENDHLSL
        }
    }
}
