Shader "Polaris/Training hall"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 pos:SV_POSITION; half3 tint:COLOR; float2 uv:TEXCOORD0; float3 local:TEXCOORD1; };
            Output vert(Input v)
            {
                Output o;
                o.pos=UnityObjectToClipPos(v.vertex);
                float3 n=UnityObjectToWorldNormal(v.normal);
                float shade=.88+.16*n.y-.14*n.x-.04*n.z;
                o.tint=saturate(v.color.rgb*shade);
                o.local=v.vertex.xyz;
                o.uv=v.uv;
                return o;
            }
            float contact(float2 p,float2 center,float2 extent)
            {
                return saturate(length(max(abs(p-center)-extent,0))*.85);
            }
            half4 frag(Output i):SV_Target
            {
                half alpha=tex2D(_MainTex,i.uv).a;
                clip(alpha-.06);
                float3 p=i.local;
                half3 c=i.tint;
                // Broad skylight bands and soft contact shading without lights or shadow maps.
                if(p.y<.06 && max(c.r,max(c.g,c.b))<.65)
                {
                    float2 q=p.xz;
                    float shade=contact(float2(abs(q.x),q.y),float2(8,4),float2(.65,.5));
                    shade=min(shade,contact(q,float2(4,19.7),float2(1.9,2.1)));
                    shade=min(shade,contact(q,float2(13,15),float2(2.55,2.9)));
                    shade=min(shade,contact(q,float2(0,13),float2(.52,9)));
                    shade=min(shade,contact(q,float2(-8.6,6),float2(8.3,.18)));
                    float stripe=smoothstep(.06,.16,abs(frac((q.y+q.x*.32)*.25)-.5));
                    float sky=saturate(1-abs(q.x+2)*.16)*stripe;
                    c=c*(.55+.42*shade)+half3(.18,.19,.18)*sky*shade;
                }
                else if(max(c.r,max(c.g,c.b))<.65)
                    c*=.72+.38*saturate(p.y*.36);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                return half4(c,alpha);
            }
            ENDHLSL
        }
    }
}
