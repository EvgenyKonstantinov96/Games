Shader "ZSR/Panorama"
{
    Properties
    {
        [MainTexture] _BaseMap ("Sky and skyline", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _SkyFraming ("Sky framing", Vector) = (186,1.5,.64,.067)
        _HorizonColor ("Horizon haze", Color) = (.34, .39, .47, 1)
        [HDR] _SunsetTint ("Backlit clouds", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+450" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _SkyFraming;
                half4 _BaseColor;
                half4 _HorizonColor;
                half4 _SunsetTint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float height : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                // On a wide tablet show more of the panorama on both axes.
                // The lateral margin covers camera yaw at the edge of the road.
                float span = max(_SkyFraming.x, (208.0 / abs(UNITY_MATRIX_P._m00) + 16.0)
                    / min(_SkyFraming.z, 1.0 - _SkyFraming.z));
                output.uv = world.xy * float2(1.0, _SkyFraming.y) / span + _SkyFraming.zw;
                output.height = world.y;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 sky = (half3)SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, clamp(input.uv, .003, .997)).rgb * _BaseColor.rgb;
                // Backlight the bright gaps, keeping the towers, smoke and
                // high cloud bank cool. Reuse the painted cloud detail.
                half gap = (half)smoothstep(.28h, .60h, max(sky.r, sky.g));
                half band = (half)(1.0 - smoothstep(14.0, 38.0, input.height));
                half3 lit = sky * lerp(half3(1, 1, 1), _SunsetTint.rgb, band * gap);
                return half4(lerp(_HorizonColor.rgb, lit, smoothstep(-1.0, 10.0, input.height)), 1);
            }
            ENDHLSL
        }
    }
}
