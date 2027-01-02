Shader "ZSR/Apartment"
{
    Properties
    {
        _MainTex("Atlas",2D)="white" {}
        _Actor("Resident",Float)=0
        _Role("Role",Float)=0
        [HideInInspector] _Backdrop("Interior",Float)=0
        [HideInInspector] _Rooms("Occupancy and wall",Vector)=(1,1,.705,.397)
        [HideInInspector] _Metres("Floor projection",Vector)=(9,15,0,0)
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
                float4 _Rooms, _Metres;
                float _Actor, _Role, _Backdrop;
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
            float3 UnlitRoom(float3 surface, float amount)
            {
                float grey=dot(surface,float3(.21,.72,.07));
                #ifdef UNITY_COLORSPACE_GAMMA
                    float3 dim=lerp(grey.xxx,surface,.34)*float3(.23,.30,.39)+float3(.014,.028,.052);
                #else
                    float3 dim=lerp(grey.xxx,surface,.34)*float3(.048,.078,.124)+float3(.001,.002,.004);
                #endif
                return lerp(surface,dim,amount);
            }
            float Shade(float2 delta)
            {
                // Dark contact under both feet, soft pool falling away from the lamps.
                float2 core=delta*float2(2.4,4.0);
                float2 penumbra=(delta+float2(.08,.27))*float2(1.63,1.3);
                float blur=saturate(1-dot(penumbra,penumbra));
                return .56*saturate(1-dot(core,core))+.42*blur*blur;
            }
            float LockedBay(float2 uv)
            {
                float upper=smoothstep(_Rooms.z-.022,_Rooms.z+.035,uv.y)*(1-smoothstep(.92,.944,uv.y));
                float alcove=smoothstep(.048,.080,uv.x)*(1-smoothstep(.746,.79,uv.x));
                float right=smoothstep(_Rooms.w-.008,_Rooms.w+.008,uv.x);
                return upper*alcove*(1-lerp(_Rooms.x,_Rooms.y,right));
            }

            float Pool(float2 uv,float2 centre,float2 scale)
            {
                float2 d=(uv-centre)*scale;
                float k=saturate(1-dot(d,d));
                return k*k;
            }

            float3 Interior(float2 uv)
            {
                float3 room=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv).rgb;
                float2 floorXZ=(uv-.5)*_Metres.xy;
                // The path to the radio shares the rear half with the clinic.
                // Select the nearest work strip, not a quadrant of the image.
                float2 crew=uv.y>.674 ? (uv.x<_Rooms.w?_P2.xy:_P3.xy)
                                      : (uv.x<.672?_P0.xy:_P1.xy);
                float occlusion=Shade(floorXZ-crew);
                // Only modulate local pools. Keep the sky and the hallway lit.
                float2 pulse=sin(_Time.y*float2(2.1,3.8));
                float lamp=Pool(uv,float2(.426,.398),float2(7.5,9.0));
                float entry=Pool(uv,float2(.477,.244),float2(9,12));
                float monitor=Pool(uv,float2(.803,.702),float2(14,24));
                room*=1+(.066*pulse.x+.03*pulse.y)*lamp+.04*pulse.y*entry;
                room+=float3(.025,.15,.13)*monitor*(.75+.25*pulse.x);
                #ifdef UNITY_COLORSPACE_GAMMA
                    occlusion*=.67;
                #endif
                return UnlitRoom(room,LockedBay(uv))*(1-occlusion);
            }
            float4 Frag(F f):SV_Target
            {
                if(_Backdrop>.5) return float4(Interior(f.uv),1);
                float3 p=f.world+float3(0,600,0);
                float3 n=normalize(f.normal);
                float3 albedo=f.color;
                float2 q=p.xz;
                float3 glow=0;
                float shadow=1;
                float2 pool=float2(abs(abs(q.x)-2.69)-.95,q.y>0?q.y-3.10:q.y+1.85);
                if(_Metres.z>.5)
                {
                    float2 source=q.y>3 ? (q.x<-1.0 ? float2(-3.39,4.9) : float2(.56,5.1))
                                         : (q.x>2 ? float2(3.2,2.1) : float2(-.8,.40));
                    pool=q-source;
                }
                float warmth=rcp(1+dot(pool,pool)*.97);
                float flicker=.95+.05*sin(_Time.y*2.7+q.x*1.7);
                float3 light=float3(.39,.50,.66)+float3(1.25,.78,.32)*warmth*flicker;
                if(_Metres.z>.5)
                {
                    if(q.y>3 && q.x<-1) light=lerp(light,float3(.72,1.02,1.08),.24);
                    if(q.y>1 && q.y<3 && q.x>2) light+=float3(.01,.19,.16);
                }
                else if(q.y>0 && q.x<0)light=lerp(light,float3(.64,1.06,1.13),.50);
                light*=.66+.44*saturate(dot(n,float3(-.32,.81,-.48)));
                if(_Actor>.5)
                {
                    albedo=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,f.uv).rgb;
                    // Slots 40 and 41 in character_atlas.py are the garments.
                    // A height mask alone painted hair, tools and exposed arms.
                    if(_Role>1.5)
                    {
                        float cloth=step(.25,f.uv.y)*step(f.uv.y,.625)*step(f.uv.x,.75);
                        cloth*=smoothstep(.88,1.08,p.y)*.87;
                        float3 pigment=_Role<2.5?float3(.12,.77,.71):float3(.98,.42,.069);
                        float weave=dot(albedo,float3(.31,.58,.11));
                        albedo=lerp(albedo,pigment*(.27+1.25*weave),cloth);
                    }
                    float edge=1-saturate(dot(n,float3(0,.63,-.777)));
                    float3 key=_Role==2 ? float3(.40,.86,1) : float3(1,.58,.25);
                    glow=key*edge*edge*(.13+.42*saturate(n.z+.23));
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
                float closed=_Metres.z>.5 ? LockedBay(.5+q/_Metres.xy)
                    : (q.y>0 ? 1-(q.x<0 ? _Rooms.x : _Rooms.y) : 0);
                return float4(UnlitRoom((albedo*light+glow)*shadow,closed),1);
            }
            ENDHLSL
        }
    }
}
