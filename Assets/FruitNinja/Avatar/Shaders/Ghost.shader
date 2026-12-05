// Ghost.shader de Thibault Harquin, corrigé en séance 3 (fourni tel quel en Part 4)
// Modifications :
//  1. Toutes les propriétés matériau sont dans le CBUFFER UnityPerMaterial, déclaré une seule fois
//     dans un bloc HLSLINCLUDE commun aux deux passes : shader compatible SRP Batcher.
//  2. Le Fresnel module aussi l'alpha (_CenterAlpha) : contour lisible, centre discret.
//  3. Le tiling/offset de la texture est appliqué (TRANSFORM_TEX).
//  4. Varyings initialisées à zéro (évite les avertissements de compilation sur certaines plateformes).
// Les noms de propriétés d'origine sont conservés pour ne pas casser les matériaux existants.
Shader "Custom/Ghost"
{
    Properties
    {
        [MainTexture] baseColorTexture ("Base Texture", 2D) = "white" {}
        [MainColor] _Color ("Color", Color) = (0,0.8,0.8,1)
        _GhostVisibility ("Visibility", Range(0,1)) = 1
        _MaxAlpha ("Max Alpha", Range(0,1)) = 0.5
        _FresnelPower ("Fresnel Power", Float) = 2
        _CenterAlpha ("Center Alpha (x Max Alpha)", Range(0,1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Même CBUFFER dans toutes les passes : condition de compatibilité SRP Batcher.
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 baseColorTexture_ST;
            float  _GhostVisibility;
            float  _MaxAlpha;
            float  _FresnelPower;
            float  _CenterAlpha;
        CBUFFER_END
        ENDHLSL

        // Prépasse de profondeur, exécutée uniquement par la Render Objects Renderer Feature
        // (LightMode Tags = GhostPrepass, Event = BeforeRenderingTransparents).
        Pass
        {
            Name "GhostPrepass"
            Tags { "LightMode"="GhostPrepass" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing                    // instanciation stéréo (Single Pass Instanced / Multiview)

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(baseColorTexture);
            SAMPLER(samplerbaseColorTexture);

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS  = GetWorldSpaceViewDir(positionWS);
                OUT.uv         = TRANSFORM_TEX(IN.uv, baseColorTexture);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                half4 tex      = SAMPLE_TEXTURE2D(baseColorTexture, samplerbaseColorTexture, IN.uv);
                float3 normal  = normalize(IN.normalWS);
                float3 viewDir = normalize(IN.viewDirWS);
                float fresnel  = pow(1.0 - saturate(dot(normal, viewDir)), _FresnelPower);
                float3 color   = (tex.rgb + _Color.rgb * fresnel) * 0.5;
                // Le Fresnel module aussi l'opacité : bords lisibles, centre discret.
                float alpha    = _GhostVisibility * _MaxAlpha * lerp(_CenterAlpha, 1.0, fresnel);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
