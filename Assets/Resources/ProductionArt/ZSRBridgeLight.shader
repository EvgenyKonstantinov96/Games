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
            #pragma target 3.0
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
            float4 _ZSRRupture; // world XZ, shader mask strength

            struct Vertex { float4 position : POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varying { float4 position : SV_POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; float2 split : TEXCOORD1; };

            Varying Vert(Vertex input)
            {
                Varying output;
                output.position = TransformObjectToHClip(input.position.xyz);
                float3 world = TransformObjectToWorld(input.position.xyz);
                output.split = (world.xz - _ZSRRupture.xy) / float2(1.25,1.88);
                output.uv = input.uv;
                output.color = input.color;
                // A 2 cm stud becomes subpixel well before the rail lights.
                bool stud = input.uv.y < -.5 && input.position.y < .01;
                float distanceFade = stud ? smoothstep(10.0, 29.0, output.position.w)
                                          : smoothstep(18.0, 64.0, output.position.w);
                if (input.uv.y >= 0)
                {
                    // Return is strongest along the sightline of a wet track.
                    // Evaluate in world space so two halves of a wrapped spill
                    // agree as the camera moves. No screen-space reflection.
                    float3 eye = GetCameraPositionWS() - world;
                    float crossSlope = eye.x * eye.x / max(dot(eye, eye), .01);
                    distanceFade += (1.0 - distanceFade) * .46 * smoothstep(.012, .28, crossSlope);
                    half3 amber = (half3)lerp(half3(2.62h, 1.02h, .22h), _Tint.rgb, .16h);
                    half3 service = (half3)lerp(half3(1.06h, 1.48h, 1.93h), _Tint.rgb, .20h);
                    output.color.rgb = lerp(amber, service, input.color.r);
                }
                output.color.a *= (half)(1.0 - distanceFade);
                return output;
            }

            half4 Frag(Varying input) : SV_Target
            {
                // Resolve derivatives before branching. Studs, metal and lenses
                // share the draw with the road but need neither texture fetch.
                float4 dx = ddx(input.uv), dy = ddy(input.uv);
                float edgeDistance=max(abs(input.split.x),abs(input.split.y));
                input.color.a*=(half)(1.0-_ZSRRupture.z*(1.0-smoothstep(1.0,1.13,edgeDistance)));
                UNITY_BRANCH if (input.uv.y < -.5)
                {
                    half3 color = input.color.rgb;
                    if (input.uv.y < -1.5)
                    {
                        // One antialiased inset with a warm rim and a pale core.
                        float2 center = abs(input.uv.xy - float2(.5, -2.5));
                        float2 footprint = abs(dx.xy) + abs(dy.xy);
                        float blur = clamp(.5 * max(footprint.x, footprint.y), .02, .23);
                        float edge = max(center.x, center.y * 1.22);
                        float inner = max(center.x, center.y * 2.25);
                        half rim = (half)(1.0 - smoothstep(.405 - blur, .405 + blur, edge));
                        half bulb = (half)(1.0 - smoothstep(.335 - blur, .335 + blur, inner));
                        color = (half3)lerp(half3(.11h, .14h, .19h),
                            lerp(half3(1.54h, .44h, .06h), color * half3(2.h, 1.25h, .82h), bulb), rim);
                    }
                    return half4(color, 1) * input.color.a;
                }
                half4 ripple = (half4)SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, input.uv.xy, dx.xy, dy.xy);
                half gloss = (half)SAMPLE_TEXTURE2D_GRAD(_Surface, sampler_Surface, input.uv.zw, dx.zw, dy.zw).a;
                // Most of the deck has gloss between .17 and .34. Resolve
                // that grain as well as the sparse pools of standing water.
                half sheen = (half)smoothstep(.19h, .34h, gloss);
                half water = (half)smoothstep(.42h, .86h, gloss);
                half highlight = (half)(ripple.a * (.28h + .72h * ripple.r) * (.42h + .52h * sheen + .45h * water));
                return half4(input.color.rgb * highlight, 0) * input.color.a;
            }
            ENDHLSL
        }
    }
}
