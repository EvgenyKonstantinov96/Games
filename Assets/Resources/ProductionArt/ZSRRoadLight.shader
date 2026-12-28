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

            half4 RoadFragment(Varyings input) : SV_Target
            {
                float2 p = input.shape.xy;
                float d2 = dot(p,p);
                half falloff = (half)saturate(1.0 - d2);
                half a = input.tint.a * falloff * falloff;
                if (input.shape.z < .5)
                    return half4(input.tint.rgb * a, a);

                if (input.shape.z < 1.5)
                {
                    // The impact fractures the far edge. The thin ring gets
                    // wider as it spreads, then disappears before the quad edge.
                    float t = input.shape.w;
                    float radius = .14 + t * (1.24 - .54 * t);
                    float r = sqrt(d2);
                    float width = .048 + .053 * t + fwidth(r);
                    float arc = saturate(1.0 - abs(r - radius) / width);
                    float split = saturate(.62 + .61*p.x - .43*p.y + 1.4*p.x*p.y);
                    a = (half)(input.tint.a * arc * split * saturate(5.0 * (1.0 - d2)));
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
