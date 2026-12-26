Shader "ZSR/Panorama"
{
    Properties
    {
        [MainTexture] _BaseMap ("Sky and skyline", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _SkyFraming ("Sky framing", Vector) = (186,1.5,.64,.067)
        _HorizonColor ("Horizon haze", Color) = (.34, .39, .47, 1)
        _Afterglow ("Gap center, power and warmth", Vector) = (0, .137, 1, .18)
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
                half4 _Afterglow;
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
                // Fit to the widest sprint frustum once per aspect. Fitting
                // to m00 alone made the painted city breathe against the 3D one.
                float aspect = abs(UNITY_MATRIX_P._m11 / UNITY_MATRIX_P._m00);
                float span = max(_SkyFraming.x, (112.0 * max(aspect, .45) + 16.0)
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
                half2 offset = (half2)((input.uv - _SkyFraming.zw) / float2(1, _SkyFraming.y)) - _Afterglow.xy;
                half2 radius = offset * half2(5.8h, 8.5h);
                half glow = (half)saturate(1.h - dot(radius, radius));
                half key = glow * glow * gap * _Afterglow.z;
                // Peel warm lit cloud edges off the darker smoke and roofs.
                // Keep a blue ceiling over the sunset; no second texture read.
                half band = (half)(1.0 - smoothstep(14.0, 38.0, input.height));
                half3 lit = sky * (half3)lerp(half3(1, 1, 1), _SunsetTint.rgb, gap * (.45h * band + .55h * glow));
                lit += half3(.86h, .56h, .21h) * (key * _Afterglow.w);
                lit *= (half3)lerp(half3(.83h, .91h, 1.08h), half3(1, 1, 1), max(band, glow));
                return half4(lerp(_HorizonColor.rgb, lit, smoothstep(-1.0, 10.0, input.height)), 1);
            }
            ENDHLSL
        }
    }
}
