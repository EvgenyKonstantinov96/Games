Shader "ZSR/Apartment"
{
    Properties
    {
        _MainTex("Atlas",2D)="white" {}
        _Actor("Resident",Float)=0
        _Role("Role",Float)=0
        [HideInInspector] _P0("Contact 0",Vector)=(50,50,0,0)
        [HideInInspector] _P1("Contact 1",Vector)=(50,50,0,0)
        [HideInInspector] _P2("Contact 2",Vector)=(50,50,0,0)
        [HideInInspector] _P3("Contact 3",Vector)=(50,50,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _P0, _P1, _P2, _P3;
                float _Actor, _Role;
            CBUFFER_END
            struct V { float4 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct F { float4 position:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; float3 color:COLOR; };
            F Vert(V v)
            {
                F o;
                o.world=TransformObjectToWorld(v.position.xyz);
                o.position=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.uv=v.uv;
                o.color=v.color.rgb;
                return o;
            }
            float Foot(float2 p, float2 centre)
            {
                float2 d=(p-centre)*float2(1.6,2.1);
                return saturate(1-dot(d,d));
            }
            float4 Frag(F f):SV_Target
            {
                float3 p=f.world+float3(0,600,0);
                float3 n=normalize(f.normal);
                float3 albedo=f.color;
                float2 q=p.xz;
                float3 glow=0;
                float shadow=1;
                float2 pool=float2(abs(abs(q.x)-2.69)-.95,q.y>0?q.y-3.10:q.y+1.85);
                float warmth=rcp(1+dot(pool,pool)*.97);
                float flicker=.95+.05*sin(_Time.y*2.7+q.x*1.7);
                float3 light=float3(.39,.50,.66)+float3(1.25,.78,.32)*warmth*flicker;
                if(q.y>0 && q.x<0)light=lerp(light,float3(.64,1.06,1.13),.50);
                light*=.66+.44*saturate(dot(n,float3(-.32,.81,-.48)));
                if(_Actor>.5)
                {
                    albedo=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,f.uv).rgb;
                    float cloth=saturate((p.y-.85)*5)*saturate((1.68-p.y)*8);
                    if(_Role>1.5)albedo=lerp(albedo,(_Role<2.5?float3(.40,.98,.92):float3(1,.57,.17))*(.36+albedo.g),cloth);
                    float edge=1-saturate(dot(n,float3(0,.82,-.57)));
                    glow=float3(.95,.60,.28)*edge*edge*.48;
                    light+=float3(.38,.29,.21);
                }
                else
                {
                    if(p.y<.03)
                    {
                        float ao=Foot(q,_P0.xy)+Foot(q,_P1.xy)+Foot(q,_P2.xy)+Foot(q,_P3.xy);
                        shadow=1-.67*saturate(ao);
                        shadow*=.65+.35*saturate((5.26-max(abs(q.x),abs(q.y)))*1.95);
                        shadow*=.7+.3*saturate(abs(q.y+.23)*1.76);
                        shadow*=.82+.18*saturate(abs(pool.y)*1.15);
                    }
                    float2 grain=frac(q*float2(171.2,38.7));
                    albedo*=.94+.10*frac(dot(grain,grain.yx)*17);
                    if(f.color.r>.98 || (f.color.g>.78 && f.color.b>.89))
                        glow=f.color*.72*flicker;
                    if(q.y>4.78)glow+=float3(.11,.18,.31)*saturate(n.y+.66);
                }
                return float4((albedo*light+glow)*shadow,1);
            }
            ENDHLSL
        }
    }
}
