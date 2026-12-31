Shader "ZSR/Rupture"
{
    Properties { [MainTexture] _BaseMap("Highway", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varying { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float3 local : TEXCOORD1; half3 data : COLOR; };
            Varying Vert(Vertex i)
            {
                Varying o;
                o.position=TransformObjectToHClip(i.position.xyz);
                o.local=i.position.xyz;
                o.uv=i.uv;
                o.data=i.color.rgb;
                return o;
            }
            half4 Frag(Varying i) : SV_Target
            {
                float3 n=normalize(cross(ddy(i.local),ddx(i.local)));
                half facet=(half)(.42+.58*abs(dot(n,float3(.51,.81,-.29))));
                half3 road=(half3)SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half grain=(half)SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,float2(i.local.x+i.local.z,i.local.y)*.86).r;
                half rim=(half)saturate(1.0+i.local.y*4.0);
                half3 stone=lerp(half3(.145,.16,.19),half3(.37,.335,.29),rim);
                half3 aggregate=(half3)(stone*(.54h+1.24h*grain)+.085h*smoothstep(.43h,.63h,grain));
                half3 base=lerp(road,aggregate,i.data.y);
                base=lerp(base,half3(.56,.23,.09),i.data.z);
                half ambient=(half)saturate(1.0+i.local.y*.77);
                half3 lit=base*i.data.x*facet*ambient + half3(.012,.017,.028)*ambient;
                return half4(lit,1);
            }
            ENDHLSL
        }
    }
}
