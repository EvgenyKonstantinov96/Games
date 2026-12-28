Shader "ZSR/Character"
{
    Properties
    {
        [MainTexture] _BaseMap("Clothing, skin and gear", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Relief", Range(0,1)) = .5
        _MetallicGlossMap("Metal and smoothness", 2D) = "black" {}
        _Smoothness("Finish", Range(0,1)) = 1
        _EmissionMap("Illuminated details", 2D) = "black" {}
        [HDR] _EmissionColor("Illumination", Color) = (1,1,1,1)
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _AlphaToMask("Alpha to mask", Float) = 0
        [HideInInspector] _Cutoff("Cutoff", Float) = .5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "CharacterForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CharacterVertex
            #pragma fragment CharacterFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            // All nine models share the same complete atlas, including distant LODs.
            #define _NORMALMAP 1
            #define _EMISSION 1
            #define _METALLICSPECGLOSSMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            // All nine FBXs use white RGB and baked occlusion in alpha.
            // Separate relief pieces have equal channels or zero RGB.
            Varyings CharacterVertex(Attributes input, half4 paint : COLOR, out half cavity : TEXCOORD4)
            {
                cavity = saturate(paint.r - paint.a);
                return LitPassVertex(input);
            }

            half4 CharacterFragment(Varyings input, half cavity : TEXCOORD4) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData surface;
                InitializeStandardLitSurfaceData(input.uv, surface);
                // Ambient contact under straps and seam lips. Preserve
                // direct key highlights and avoid a new texture fetch.
                half contact = (half)(1.0h - cavity);
                surface.occlusion *= contact;
                surface.albedo *= (half)(1.0h - .32h * cavity);
                InputData lighting;
                InitializeInputData(input, surface.normalTS, lighting);
                // Reduce specular sparkle where sub-pixel folds or buckles
                // cover several normals. Preserve highlights on broad surfaces.
                half3 dx = (half3)ddx(lighting.normalWS);
                half3 dy = (half3)ddy(lighting.normalWS);
                half spread = (half)min(.20h, .24h * (dot(dx,dx) + dot(dy,dy)));
                surface.smoothness = (half)(surface.smoothness * (1.0h - spread));
                InitializeBakedGIData(input, lighting);
                half3 lit = UniversalFragmentPBR(lighting, surface).rgb;

                // Cool sky on one edge, amber bridge lights on the other.
                // The broad cloth folds drive the rim, not individual normal map texels.
                half3 n = (half3)NormalizeNormalPerPixel(input.normalWS);
                half graze = (half)(1.0h - saturate(abs(dot(n, lighting.viewDirectionWS))));
                half edge = graze * graze * (half)saturate(0.8h + 0.8h * n.y);
                half3 spill = (half3)lerp(half3(.11h, .22h, .36h), half3(.54h, .245h, .075h),
                                   saturate(.48h + .8h * n.x));
                // Let the sky catch the upper planes of the pack, cheekbones
                // and raised knees. Modulate by albedo so creases stay dark.
                // Keep the fill smooth across LODs, even at grazing angles.
                half sky = (half)saturate(.38h + .62h * n.y - .24h * n.x);
                half3 bounce = surface.albedo * (half3(.09h, .11h, .14h)
                    + sky * half3(.145h, .176h, .235h));
                // Grazing cloth reflects light along folds. Use the existing
                // filtered normal and smoothness maps so distant stitches
                // fade with their mip level. Leave metal and wet eyes alone.
                half rough = (half)saturate((.38h - surface.smoothness) * 5.0h);
                half textile = (half)(rough * (1.0h - surface.metallic));
                half nap = (half)saturate(.5h + dot((half3)lighting.normalWS - n,
                                                       half3(.7h, 1.65h, -.3h)));
                half fibre = (half)(graze * textile * (.18h + .46h * nap));
                half3 accent = (half3)(bounce + spill * edge * (.65h + .35h * surface.smoothness)
                    + fibre * (surface.albedo * .74h + half3(.043h,.054h,.076h)));
                // Wide sky bounce for dark jackets and infected faces. A
                // secondary warm shoulder picks up the low light over the road.
                half shadow = (half)saturate(1.0h - 2.2h * max(lit.r, max(lit.g, lit.b)));
                half shoulder = (half)saturate(.91h * n.y + .44h * n.x);
                accent += (half3)(half3(.085h, .122h, .17h) * (shadow * sky)
                    + half3(.31h, .132h, .045h) * (shoulder * shoulder * (.21h + .79h * graze)));
                #ifndef UNITY_COLORSPACE_GAMMA
                    accent *= .36h;
                #endif
                lit += accent * contact * (half3)saturate(1.0h - lit);
                return half4(MixFog(lit, lighting.fogCoord), 1.0h);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
