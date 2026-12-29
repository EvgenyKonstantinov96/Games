Shader "ZSR/RoadLight"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-17" }
        Pass
        {
            // Contact occlusion uses premultiplied alpha. Light uses zero
            // coverage, so it leaves the road detail and scene alpha intact.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex RoadVertex
            #pragma fragment RoadFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float4 shape : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 tint : COLOR;
                float4 shape : TEXCOORD0;
            };
            Varyings RoadVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.tint = input.color;
                output.shape = input.shape;
                return output;
            }

            // Low-cost continuous noise for torn scorch edges and drifting
            // smoke. No additional texture or wall-clock animation.
            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float Clouds(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3.0-2.0*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                    lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            half4 RoadFragment(Varyings input) : SV_Target
            {
                float2 p = input.shape.xy;
                float d2 = dot(p,p);
                half falloff = (half)saturate(1.0 - d2);
                half a = input.tint.a * falloff * falloff;
                if (input.shape.z > 3.5)
                {
                    float t=input.shape.w;
                    bool smoke=input.shape.z>4.5;
                    float2 coord=p*3.1+(smoke?float2(-t*1.4,-t*2.7):float2(0,0));
                    float cloud=Clouds(coord)*.67+Clouds(coord*2.3)*.33;
                    float ragged=d2+(cloud-.5)*.49;
                    float coverage=(1.0-smoothstep(.12,.85,ragged))*saturate((1.0-d2)*5);
                    float3 fire=float3(1,.27,.034);
                    float3 albedo=input.tint.rgb;
                    if(smoke)
                    {
                        float flame=saturate(1.0-3.4*t);
                        float rim=1.0-smoothstep(.02,.23,abs(ragged-.45));
                        albedo=albedo*(.51+cloud*.95)+fire*flame*(.73+rim*.88);
                        albedo+=float3(.19,.16,.13)*rim*saturate(p.y+.32)*cloud;
                        coverage*=.35+.59*cloud;
                    }
                    else
                    {
                        albedo+=fire*t*t*(.14+smoothstep(.59,.8,cloud));
                    }
                    #ifndef UNITY_COLORSPACE_GAMMA
                        albedo*=albedo;
                    #endif
                    half alpha=(half)(coverage*input.tint.a);
                    return half4((half3)albedo*alpha,alpha);
                }
                if (input.shape.z < .5)
                    return half4(input.tint.rgb * a, a);

                if (input.shape.z < 1.5)
                {
                    // The impact fractures the far edge. The thin ring gets
                    // wider as it spreads, then disappears before the quad edge.
                    float t = input.shape.w;
                    float radius = .14 + t * (1.24 - .54 * t);
                    float r = sqrt(d2);
                    float aa = fwidth(r);
                    float width = .048 + .053 * t + aa;
                    float arc = saturate(1.0 - abs(r - radius) / width);
                    float split = saturate(.62 + .61*p.x - .43*p.y + 1.4*p.x*p.y);
                    // The returning wave trails the strike. Break it on the
                    // opposite side and merge both waves at subpixel scale.
                    float gap = .235 * saturate(5.0 * t);
                    float echo = saturate(1.0 - abs(r - radius + gap) / (.033 + aa));
                    float wake = echo * saturate(.47 - p.x - .66*p.y) * saturate(6.0*t - .6);
                    float energy = (arc * split + .56 * wake) / (1.0 + 5.0 * aa);
                    a = (half)(input.tint.a * saturate(energy) * saturate(5.0 * (1.0 - d2)));
                }
                else if (input.shape.z > 2.5)
                {
                    // Lens bloom has a tight core. Floor reflections are wider.
                    a = (half)(a / (1.0 + 13.0 * d2));
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    a *= .48h;
                #endif
                return half4(input.tint.rgb * a, 0);
            }
            ENDHLSL
        }
    }
}
