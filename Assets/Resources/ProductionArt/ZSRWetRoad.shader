Shader "ZSR/WetRoad"
{
    Properties
    {
        [MainTexture] _BaseMap("Pavement", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Relief", Range(0,1)) = .5
        _MetallicGlossMap("Metal and smoothness", 2D) = "black" {}
        _Smoothness("Finish", Range(0,1)) = 1
        [HDR] _EmissionColor("Horizon reflection", Color) = (1,1,1,1)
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
            Name "WetRoadForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment WetRoadFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #define _NORMALMAP 1
            #define _METALLICSPECGLOSSMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            half4 WetRoadFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData surface;
                InitializeStandardLitSurfaceData(input.uv, surface);
                InputData lighting;
                InitializeInputData(input, surface.normalTS, lighting);
                InitializeBakedGIData(input, lighting);
                half3 lit = UniversalFragmentPBR(lighting, surface).rgb;

                // Approximate the sky reflected in the water film. Reuse the
                // filtered packed map so the glints travel with the pavement.
                half3 v = (half3)lighting.viewDirectionWS;
                // The authored asphalt spends most of its range at .14-.18
                // smoothness. Let the tyre tracks read under shallow water.
                half wet = (half)smoothstep(.12h, .46h, surface.smoothness);
                half paint = (half)smoothstep(.36h, .64h, surface.albedo.r);
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint = (half)smoothstep(.11h, .37h, surface.albedo.r);
                #endif
                half graze = (half)saturate(1.0h - 1.65h * v.y);
                half crossSlope = (half)(v.x - 1.45h * lighting.normalWS.x);
                // Widen subpixel reflections and conserve their energy while
                // steering. Use the existing normal instead of a second ripple map.
                half blur = (half)min(.18h, .45h * fwidth(crossSlope));
                half width = (half)(.118h + blur);
                half ribbon = (half)saturate(1.0h - abs(crossSlope) / width);
                half3 reflection = (half3)(half3(.15h, .27h, .43h) * (.35h + .65h * graze)
                    + (half3)_EmissionColor.rgb * (ribbon * ribbon * (.118h / width) * (.48h + .52h * wet)));
                // Low amber rails reflected in the outer wet tracks. Fade
                // across paint and at extreme distance with the sky below.
                half railWidth = (half)(.092h + blur);
                half rail = (half)saturate(1.0h - abs(abs(crossSlope) - .255h) / railWidth);
                reflection += (half3)(half3(.66h,.26h,.058h) * (rail * rail * wet * (.092h/railWidth)));
                // No sky stripe on the bridge fascia or in the deep distance.
                half visibility = (half)(saturate(input.normalWS.y) * smoothstep(.04h, .17h, v.y));
                half amount = (half)(visibility * wet * (.16h + .49h * graze) * (1.0h - .68h * paint));
                // Retroreflective paint retains the same chips and worn edges
                // as the original map. Keep it legible in the bridge shadow.
                lit += (half3)(surface.albedo * (paint * .24h) * saturate(1.0h - lit));
                #ifndef UNITY_COLORSPACE_GAMMA
                    amount *= .30h;
                #endif
                lit += reflection * amount * (half3)saturate(1.0h - lit);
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
