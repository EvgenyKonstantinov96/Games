Shader "ZSR/CityDistance"
{
    Properties
    {
        [MainTexture] _BaseMap("Facade", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _EmissionMap("Lit interiors", 2D) = "black" {}
        [HDR] _EmissionColor("Window light", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "DistantCity"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _EmissionColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 daylight : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                Light sun = GetMainLight();
                half3 normal = TransformObjectToWorldNormal(input.normalOS);
                half faceLight = saturate(dot(normal, sun.direction));
                // Keep the side facing away from the sun cool and readable.
                output.daylight = half3(.39h, .44h, .52h) + sun.color * (.35h * faceLight);
                #if defined(_FOG_FRAGMENT)
                    output.fog = position.positionVS.z;
                #else
                    output.fog = ComputeFogFactor(position.positionCS.z);
                #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                half3 wall = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half3 windows = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb;
                half3 lit = wall * _BaseColor.rgb * input.daylight + windows * _EmissionColor.rgb;
                #if defined(_FOG_FRAGMENT)
                    real fog = ComputeFogFactorZ0ToFar(max(-input.fog - _ProjectionParams.y, 0));
                #else
                    real fog = input.fog;
                #endif
                return half4(MixFog(lit, fog), 1);
            }
            ENDHLSL
        }
    }
}
