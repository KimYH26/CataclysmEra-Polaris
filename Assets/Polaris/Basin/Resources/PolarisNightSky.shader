Shader "Polaris/NightSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.direction = positionOS;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                half height = saturate(d.y);
                half3 sky = lerp(half3(0.012,0.025,0.059),half3(0.002,0.005,0.018),height);

                // Project the upper hemisphere onto one plane so stars stay fixed
                // across skybox faces. Each cell can contain one soft point of light.
                float2 p = d.xz * (86.0 / (1.0 + height));
                float3 seed = frac(floor(p).xyx * float3(0.1031,0.1030,0.0973));
                seed += dot(seed,seed.yzx+33.33);
                float3 noise = frac((seed.xxy+seed.yzz)*seed.zyx);
                float2 delta = frac(p) - (0.16 + 0.68*noise.xy);
                half star = saturate(1.0-dot(delta,delta)*54.0);
                sky += star*star*saturate((noise.z-0.88)*5.0)*smoothstep(0.04,0.28,height);

                // The single directional light also establishes the moon's position.
                float separation = max(0.0,1.0-dot(d,_MainLightPosition.xyz));
                half halo = rcp(1.0+separation*230.0);
                sky += half3(0.09,0.16,0.26)*halo*halo;
                half disc = 1.0-smoothstep(0.00076,0.00086,separation);
                return half4(lerp(sky,half3(0.79,0.89,1.0),disc),1);
            }
            ENDHLSL
        }
    }
}
