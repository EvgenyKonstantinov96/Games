Shader "ZSR/Bonus Gate"
{
    Properties
    {
        [MainTexture] _BaseMap ("Veil or gate sign", 2D) = "white" {}
        _ReflectionMap ("Wet asphalt", 2D) = "black" {}
        _Tint ("Veil hue", Color) = (1, 1, 1, 1)
        _Drive ("Clock, contact, pressure, release", Vector) = (0, .5, 0, 0)
        _LabelCenter ("Horizontal atlas cell midpoint", Float) = .25
        _Visibility ("Display opacity", Range(0,1)) = 1
        [Toggle] _IsVeil ("Animate veil", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_ReflectionMap);
            SAMPLER(sampler_ReflectionMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half4 _Drive;
                half _IsVeil, _Visibility, _LabelCenter;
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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                // Keep the small animated distances and derivatives in pixel precision.
                float2 uv = input.uv;
                if (_IsVeil < .5h)
                {
                    // Mirror only within this label's atlas cell for the rear face.
                    if (IS_FRONT_VFACE(face, 0, 1)) uv.x = 2 * _LabelCenter - uv.x;
                    half4 signColor = (half4)SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                    // Carry the choice colour into the border, preserving
                    // high-contrast white type in the centre of each atlas tile.
                    half borderWeight = (half)smoothstep(.12, .21, abs(uv.x - _LabelCenter));
                    signColor.rgb += (half3)(_Tint.rgb * borderWeight * (.38h+.54h*_Drive.z) * (1.0h - signColor.rgb));
                    signColor.a *= _Visibility;
                    return signColor;
                }

                if (uv.y < 0)
                {
                    uv.y += 2;
                    half4 streak = (half4)SAMPLE_TEXTURE2D(_ReflectionMap, sampler_ReflectionMap, uv);
                    return half4(_Tint.rgb * (1 + .35h * streak.r), streak.a * .82h * _Visibility);
                }

                const float separation = abs(uv.x - _Drive.y);
                const float bulge = (1 - smoothstep(.03h, .48h, separation)) *
                    _Drive.z * (4 * uv.y * (1 - uv.y));
                uv.y = saturate(uv.y - .10h * bulge * (1 - _Drive.w));
                const half4 image = (half4)SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                const float border = 1 - smoothstep(.016h, .15h, min(input.uv.x, 1 - input.uv.x));
                const float falloff = smoothstep(0.0h, .15h, input.uv.y) *
                                     smoothstep(0.0h, .13h, 1 - input.uv.y);
                const float scan = smoothstep(.85h, .995h, frac(uv.y + _Drive.x));
                const float opening = smoothstep(.04h, .43h, separation) * .85h + .15h;
                const float wave = (1 - smoothstep(.018h, .09h, abs(separation - (.06h + .80h * _Drive.w)))) *
                    _Drive.z * (1 - _Drive.w);
                // A low luminous sill gives the lane colour a ground contact.
                // The centre stays translucent and opens before crossing.
                const float sill = 1.0 - smoothstep(.018, .095, abs(uv.y - .105));
                const float opacity = falloff * ((.10h + image.a * .25h + border * .18h + sill * .36h + scan * .026h) *
                    lerp(1, opening, _Drive.z) + wave * .12h);
                const float3 veilColor = lerp(image.rgb, _Tint.rgb, .68h + wave * .25h) * (1.0 + .35 * sill);

                // Open-bottom light strips with clipped shoulders. Leave the road
                // and the central approach visible through the tinted membrane.
                float x = abs(uv.x - .5h);
                float arch = abs(max(max(x - .412h, uv.y - .80h), (x + uv.y - 1.058h) * .707h));
                float aa = clamp(.5h * fwidth(uv.x), .002h, .025h);
                float trim = 1 - smoothstep(.014h - aa, .014h + aa, arch);
                float halo = 1 - smoothstep(.0h, .085h, arch);
                float rim = (trim * .72h + halo * .22h) * falloff * lerp(1, opening, _Drive.z);
                float3 rimColor = lerp(_Tint.rgb * 1.22h, half3(1, 1, 1), trim * .26h);

                // Two low, colour-coded direction marks, brightening in sequence.
                // Stop emitting before the runner reaches the projected glyph.
                float crest = uv.y + .78h * x;
                float d = max(abs(abs(crest - .348h) - .096h) - .029h, x - .182h);
                float ink = 1 - smoothstep(-aa, aa, d);
                float glow = 1 - smoothstep(.0h, .045h, d);
                float pulse = abs(frac(4 * _Drive.x - .8h * crest) - .5h);
                float arrows = (ink * .49h + glow * .13h) * (.79h + .42h * pulse)
                    * (1 - smoothstep(.0h, .72h, _Drive.z));
                float3 arrowColor = lerp(_Tint.rgb, half3(1, 1, 1), ink * .36h);
                float3 rgb = lerp(veilColor, rimColor, saturate(2 * rim + halo * .40h));
                rgb = lerp(rgb, arrowColor, saturate(2 * arrows));
                float alpha = opacity + (1 - opacity) * max(rim, arrows);
                return half4(rgb, alpha * _Visibility);
            }
            ENDHLSL
        }
    }
}
