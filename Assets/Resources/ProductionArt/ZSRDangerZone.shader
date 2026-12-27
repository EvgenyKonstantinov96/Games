Shader "ZSR/Danger Zone"
{
    Properties
    {
        _Zone ("Charge, pattern, width, length", Vector) = (0,0,1,1)
        _Ink ("Warning", Color) = (1,.45,.12,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-5" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Zone;
                half4 _Ink;
            CBUFFER_END
            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varying { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Varying Vert(Vertex input)
            {
                Varying output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.uv = input.uv;
                return output;
            }

            // One clock for the floor, projectile and damage. No wall time
            // here, so all sweeps stop when the player opens the pause menu.
            half4 Frag(Varying input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float2 edge = (1.0 - abs(p)) * .5 * _Zone.zw;
                float inset = min(edge.x, edge.y);
                float aa = max(fwidth(inset), .002);
                float charge = saturate(_Zone.x);
                float border = 1.0 - smoothstep(.024, .024 + aa, inset);
                float glint = saturate(1.0 - inset * 7.0);
                float corner = 1.0 - smoothstep(.12, .17 + aa, max(edge.x, edge.y));
                float motion;
                float guide;
                if (_Zone.y > 1.5)
                {
                    // Paired arrows travel out of danger or into a reward.
                    // Measured in metres, anti-aliased at distance and paused with the run.
                    float2 metres = abs(p) * (.5 * _Zone.zw);
                    float inward = step(2.5, _Zone.y);
                    float across = lerp(metres.x, edge.x, inward);
                    float arrow = across + abs(frac(input.uv.y * 3.0) - .5) * .75;
                    float curve = abs(arrow - .93);
                    guide = 1.0 - smoothstep(.042, .042 + max(fwidth(curve), .002), curve);
                    float phase = across - charge * 2.5;
                    float sweep = abs(frac(phase) - .5);
                    motion = .55 * (1.0 - smoothstep(.025, .09 + fwidth(phase), sweep));
                }
                else if (_Zone.y > .5)
                {
                    // Inward circular pulse. The outer rectangle always
                    // denotes the true damage bounds, including the corners.
                    float radius = length(p);
                    float band = abs(radius - lerp(.90, .13, charge));
                    motion = 1.0 - smoothstep(.036, .036 + max(.001, fwidth(radius)), band);
                    guide = 1.0 - smoothstep(.065, .14, radius);
                }
                else
                {
                    // The boss sweep runs towards the player. Edge chevrons
                    // point out of the strip, leaving its centre translucent.
                    float z = input.uv.y * _Zone.w;
                    float distanceToFront = abs(z - (1.0 - charge) * _Zone.w);
                    motion = 1.0 - smoothstep(.055, .055 + max(.001, fwidth(z)), distanceToFront);
                    float arrow = edge.x - abs(frac(z * .92) - .5) * .63;
                    guide = (1.0 - smoothstep(.035, .035 + aa, abs(arrow - .14))) * .66;
                }
                float signal = max(max(border, corner), max(motion, guide));
                float alpha = saturate(.064 + charge * .092 + glint * .20 + signal * .68);
                float3 ink = lerp((float3)_Ink.rgb, float3(1,.98,.79), .42 * signal * charge);
                return (half4)float4(ink, alpha);
            }
            ENDHLSL
        }
    }
}
