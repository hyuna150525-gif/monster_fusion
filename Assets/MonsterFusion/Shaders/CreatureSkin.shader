// Skin for modular gene-fusion creatures.
// Every part (from any donor species) is recoloured with the SAME genetic palette, so a head from one
// species and a torso from another read as one animal:
//   skin colour = lerp(ventral, dorsal, by world-up facing) → accent where the part's pattern mask says,
//   multiplied by the baked albedo's relative luminance (keeps scales, wrinkles, crevices, AO).
// Mask: R = palette weight (0 for teeth/claws/eyes, which keep their baked colour), G = AO,
//       B = pattern, A = smoothness.
Shader "MonsterFusion/CreatureSkin"
{
    Properties
    {
        _BaseMap ("Baked albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _MaskMap ("Mask (R tint, G AO, B pattern, A smooth)", 2D) = "white" {}
        _EmissionMap ("Emission", 2D) = "black" {}
        _LumRef ("Mean skin luminance of the albedo (linear)", Float) = 0.05
        [Header(Genetic palette)]
        _Dorsal ("Dorsal", Color) = (0.3, 0.28, 0.24, 1)
        _Ventral ("Ventral", Color) = (0.5, 0.45, 0.38, 1)
        _Accent ("Accent", Color) = (0.15, 0.13, 0.1, 1)
        _TintAmount ("Palette amount", Range(0, 1)) = 1
        _PatternStrength ("Pattern strength", Range(0, 1.5)) = 0.9
        [HDR] _GlowColor ("Glow colour", Color) = (0, 0, 0, 1)
        _GlowFromMap ("Glow uses emission map luminance", Range(0, 1)) = 1
        [HDR] _VeinGlow ("Bioluminescent crevices (mutation)", Color) = (0, 0, 0, 1)
        _Wet ("Wetness", Range(0, 1)) = 0
        _Smooth ("Smoothness scale", Range(0, 2)) = 1
        [Header(Skin gene detail)]
        _DetailMap ("Detail (RG normal, B cavity, A height)", 2D) = "gray" {}
        _DetailTiling ("Detail tiling", Float) = 10
        _DetailNormal ("Detail normal strength", Range(0, 2)) = 0
        _DetailCavity ("Detail cavity darkening", Range(0, 1)) = 0.5
        _DetailSmooth ("Detail smoothness", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); TEXTURE2D(_MaskMap); TEXTURE2D(_EmissionMap);
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Dorsal, _Ventral, _Accent, _GlowColor, _VeinGlow;
                half _LumRef, _TintAmount, _PatternStrength, _GlowFromMap, _Wet, _Smooth;
                float _DetailTiling; half _DetailNormal, _DetailCavity, _DetailSmooth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Lum(half3 c) { return dot(c, half3(0.3, 0.59, 0.11)); }

            half4 frag(Varyings i) : SV_Target
            {
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, i.uv);
                half3 nTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, i.uv));
                half3 emit = SAMPLE_TEXTURE2D(_EmissionMap, sampler_BaseMap, i.uv).rgb;
                // skin gene: tileable scales / scutes / warts / chitin / smooth skin on the palette-tinted skin only
                half4 det = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv * _DetailTiling);
                half dw = saturate(mask.r) * step(0.001, _DetailNormal);
                nTS = normalize(half3(nTS.xy + (det.rg * 2 - 1) * _DetailNormal * dw * 2, nTS.z));

                half3 nGeo = normalize(i.normalWS);
                half3 t = normalize(i.tangentWS.xyz);
                half3 b = cross(nGeo, t) * i.tangentWS.w;
                half3 normalWS = normalize(mul(nTS, half3x3(t, b, nGeo)));

                // genetic palette
                half dorsal = smoothstep(-0.2, 0.6, nGeo.y);
                half3 skin = lerp(_Ventral.rgb, _Dorsal.rgb, dorsal);
                skin = lerp(skin, _Accent.rgb, saturate(mask.b * _PatternStrength));
                half rel = clamp(Lum(base.rgb) / max(_LumRef, 1e-3), 0, 2.5);
                skin *= rel;
                half3 albedo = lerp(base.rgb, skin, saturate(mask.r) * _TintAmount);
                albedo *= lerp(1, det.b * (0.85 + 0.3 * det.a), _DetailCavity * dw);
                half wet = _Wet * saturate(mask.r);
                albedo *= lerp(1, 0.75, wet);

                half3 glow = lerp(emit * _GlowColor.rgb, Lum(emit) * 4 * _GlowColor.rgb, _GlowFromMap);
                // mutation: light seeping out of the crevices between scales / wrinkles
                half crev = saturate(1 - mask.g * 1.25);
                glow += _VeinGlow.rgb * crev * crev * saturate(mask.r) * (0.75 + 0.25 * sin(_Time.y * 1.7 + i.positionWS.x * 3));

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = normalWS;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fogFactor;
                input.bakedGI = SampleSH(normalWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0;
                half sm = lerp(mask.a * _Smooth, _DetailSmooth * (0.7 + 0.3 * det.a), dw * 0.75);
                s.smoothness = saturate(lerp(sm, 0.85, wet));
                s.normalTS = nTS;
                s.occlusion = lerp(1, mask.g, 0.85);
                s.emission = glow;
                s.alpha = 1;

                half4 c = UniversalFragmentPBR(input, s);
                c.rgb = MixFog(c.rgb, input.fogCoord);
                return c;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
