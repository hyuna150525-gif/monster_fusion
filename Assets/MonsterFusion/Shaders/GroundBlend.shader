// Three-layer PBR ground for the biodome. Vertex colour R = wet mud (stream), G = mossy forest floor.
// Layers are height-blended using each layer's albedo luminance so transitions break up naturally.
Shader "MonsterFusion/GroundBlend"
{
    Properties
    {
        [Header(Dirt base)]
        _BaseA ("Albedo", 2D) = "white" {}
        [Normal] _NormA ("Normal", 2D) = "bump" {}
        _MaskA ("Mask (R metal, G AO, A smooth)", 2D) = "white" {}
        _ScaleA ("World size (m)", Float) = 3.15
        [Header(Moss)]
        _BaseB ("Albedo", 2D) = "white" {}
        [Normal] _NormB ("Normal", 2D) = "bump" {}
        _MaskB ("Mask", 2D) = "white" {}
        _ScaleB ("World size (m)", Float) = 2
        [Header(Mud)]
        _BaseC ("Albedo", 2D) = "white" {}
        [Normal] _NormC ("Normal", 2D) = "bump" {}
        _MaskC ("Mask", 2D) = "white" {}
        _ScaleC ("World size (m)", Float) = 2
        [Header(Blend)]
        _Sharp ("Blend sharpness", Range(1, 24)) = 8
        _WetDarken ("Wet darkening", Range(0, 1)) = 0.4
        _Tint ("Tint", Color) = (1, 1, 1, 1)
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

            TEXTURE2D(_BaseA); SAMPLER(sampler_BaseA); TEXTURE2D(_NormA); TEXTURE2D(_MaskA);
            TEXTURE2D(_BaseB); TEXTURE2D(_NormB); TEXTURE2D(_MaskB);
            TEXTURE2D(_BaseC); TEXTURE2D(_NormC); TEXTURE2D(_MaskC);

            CBUFFER_START(UnityPerMaterial)
                float _ScaleA, _ScaleB, _ScaleC, _Sharp, _WetDarken;
                half4 _Tint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                half4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                half4 color : TEXCOORD3;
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
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Lum(half3 c) { return dot(c, half3(0.299, 0.587, 0.114)); }

            half4 frag(Varyings i) : SV_Target
            {
                float2 w = i.positionWS.xz;
                float2 uvA = w / _ScaleA, uvB = w / _ScaleB, uvC = w / _ScaleC;
                half4 aA = SAMPLE_TEXTURE2D(_BaseA, sampler_BaseA, uvA);
                half4 aB = SAMPLE_TEXTURE2D(_BaseB, sampler_BaseA, uvB);
                half4 aC = SAMPLE_TEXTURE2D(_BaseC, sampler_BaseA, uvC);

                half wet = saturate(i.color.r), moss = saturate(i.color.g);
                half3 wt = half3((1 - wet) * (1 - moss), moss * (1 - wet), wet);
                // height blend: brighter (raised) texels win at the borders
                wt *= half3(Lum(aA.rgb), Lum(aB.rgb), Lum(aC.rgb)) + 0.35;
                wt = pow(max(wt, 1e-4), _Sharp);
                wt /= (wt.x + wt.y + wt.z);

                half3 albedo = aA.rgb * wt.x + aB.rgb * wt.y + aC.rgb * wt.z;
                half4 mA = SAMPLE_TEXTURE2D(_MaskA, sampler_BaseA, uvA);
                half4 mB = SAMPLE_TEXTURE2D(_MaskB, sampler_BaseA, uvB);
                half4 mC = SAMPLE_TEXTURE2D(_MaskC, sampler_BaseA, uvC);
                half4 mask = mA * wt.x + mB * wt.y + mC * wt.z;
                half3 nA = UnpackNormal(SAMPLE_TEXTURE2D(_NormA, sampler_BaseA, uvA));
                half3 nB = UnpackNormal(SAMPLE_TEXTURE2D(_NormB, sampler_BaseA, uvB));
                half3 nC = UnpackNormal(SAMPLE_TEXTURE2D(_NormC, sampler_BaseA, uvC));
                half3 nTS = normalize(nA * wt.x + nB * wt.y + nC * wt.z);

                half wetness = saturate(wet * 1.4);
                albedo *= lerp(1, 1 - _WetDarken, wetness) * _Tint.rgb;

                // world-space planar UVs on a Y-up surface: tangent ≈ +X, bitangent ≈ +Z
                half3 nWS = normalize(i.normalWS);
                half3 tWS = normalize(half3(1, 0, 0) - nWS * nWS.x);
                half3 bWS = cross(nWS, tWS);
                half3 normalWS = normalize(mul(nTS, half3x3(tWS, bWS, nWS)));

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
                s.smoothness = lerp(mask.a, 0.82, wetness * 0.8);
                s.normalTS = nTS;
                s.occlusion = mask.g;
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
