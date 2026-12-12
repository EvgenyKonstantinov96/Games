Shader "ZSR/Bridge Light"
{
    Properties
    {
        _BaseMap ("Ripple light", 2D) = "white" {}
        _Surface ("Deck surface", 2D) = "black" {}
        _Tint ("Chapter tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-20" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            // Premultiplied light adds a specular return without black waves
            // over the road. The marker housings in this same draw are solid.
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Surface);
            SAMPLER(sampler_Surface);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END

            struct Vertex { float4 position : POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varying { float4 position : SV_POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; };

            Varying Vert(Vertex input)
            {
                Varying output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.uv = input.uv;
                output.color = input.color;
                // Fade detail into the existing haze before it turns subpixel.
                output.color.a *= (half)(1.0 - smoothstep(18.0, 64.0, output.position.w));
                return output;
            }

            half4 Frag(Varying input) : SV_Target
            {
                half4 ripple = (half4)SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
                half gloss = (half)SAMPLE_TEXTURE2D(_Surface, sampler_Surface, input.uv.zw).a;
                half water = (half)smoothstep(.32h, .86h, gloss);
                half highlight = (half)(ripple.a * (.14h + .86h * ripple.r) * (.24h + .76h * water));
                half3 optics = (half3)lerp(half3(1.45h, .76h, .28h), _Tint.rgb, .5h);
                half4 reflected = half4(optics * highlight, 0);
                // A negative V is reserved for metal and reflector geometry.
                half4 solid = half4(input.color.rgb, 1);
                return (half4)lerp(solid, reflected, step(-.5, input.uv.y)) * input.color.a;
            }
            ENDHLSL
        }
    }
}
