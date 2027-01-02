Shader "ZSR/CityGlass"
{
    Properties
    {
        [MainTexture] _BaseMap("Facade", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Relief", Range(0,1)) = .5
        _MetallicGlossMap("Metal and smoothness", 2D) = "black" {}
        _Smoothness("Finish", Range(0,1)) = 1
        _EmissionMap("Lit interiors", 2D) = "black" {}
        [HDR] _EmissionColor("Window light", Color) = (1,1,1,1)
        _SpecColor("Horizon colour", Color) = (.57,.31,.16,1)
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
            Name "CityGlassForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment CityGlassFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #define _EMISSION 1
            #define _NORMALMAP 1
            #define _METALLICSPECGLOSSMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            half4 CityGlassFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #ifdef LOD_FADE_CROSSFADE
                    LODFadeCrossFade(input.positionCS);
                #endif
                SurfaceData surface;
                InitializeStandardLitSurfaceData(input.uv, surface);
                InputData lighting;
                InitializeInputData(input, surface.normalTS, lighting);
                InitializeBakedGIData(input, lighting);
                half3 lit = UniversalFragmentPBR(lighting, surface).rgb;

                // The authored atlas separates polished panes (.82), metal
                // frames (.45), masonry (.15-.25) and broken openings (.09).
                // Reflect the sky only in intact glass. Suppress the reflection
                // over lit interiors and keep the skyline stable at a standstill.
                half pane = (half)smoothstep(.48h, .78h, surface.smoothness);
                half interior = (half)saturate(2.4h * max(surface.emission.r, surface.emission.g));
                half3 n = (half3)lighting.normalWS;
                half3 v = (half3)lighting.viewDirectionWS;
                half3 reflected = (half3)reflect(-v, n);
                half horizon = (half)saturate(1.0h - abs(reflected.y - .058h) * 5.2h);
                half grazing = (half)(1.0h - saturate(dot(n, v)));
                half3 sky = (half3)lerp(half3(.095h, .22h, .38h), _SpecColor.rgb, horizon * horizon);
                // Mirror a distant row of roofs below the lit horizon. Use
                // the continuous reflection direction across facade seams.
                // Filter the edges before the period wraps. At distance the
                // silhouette dissolves back into the existing soft skyline.
                float strip = 11.0 * reflected.x + 7.0 * reflected.z;
                float footprint = clamp(fwidth(strip), .018, .48);
                float cell = floor(strip);
                float roof = .014 + .105 * frac(cell * .618 + .27);
                float sides = .39 - abs(frac(strip) - .5);
                float vertical = (roof - reflected.y) * 8.0;
                half silhouette = (half)(smoothstep(-footprint, footprint, min(sides, vertical))
                    * saturate(1.0 - footprint * 2.8));
                sky *= (half)(1.0h - silhouette * (.29h + .32h * horizon));
                half glass = (half)(pane * (1.0h - interior) * (.36h + .54h * grazing * grazing));
                #ifndef UNITY_COLORSPACE_GAMMA
                    glass *= .36h;
                #endif
                lit += (half3)(sky * glass * saturate(1.0h - lit));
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
