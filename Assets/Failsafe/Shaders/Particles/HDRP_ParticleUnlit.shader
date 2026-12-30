Shader "Failsafe/HDRP/Particle Unlit"
{
    Properties
    {
        [MainTexture] _MainTex ("Albedo / Mask (RGB/A)", 2D) = "white" {}
        [MainColor] [HDR] _Color ("Color Tint (HDR)", Color) = (1, 1, 1, 1)

        [Header(Emission)]
        [Toggle(_EMISSION_ON)] _EmissionEnabled ("Enable Emission", Float) = 0
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color (HDR)", Color) = (0, 0, 0, 1)

        [Header(Blending and Culling)]
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
        [Toggle(_PREMULTIPLY_ALPHA)] _PremultiplyAlpha ("Multiply Alpha Into RGB (Soft Additive)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 0

        [Header(Particle Features)]
        [Toggle(_FLIPBOOKBLENDING_ON)] _FlipbookBlending ("Flipbook Blending (UV2 + AnimBlend)", Float) = 0
        [Toggle(_PROCEDURAL_SOFT_CIRCLE)] _ProceduralSoftCircle ("Procedural Soft Circle (Default Particle)", Float) = 0

        [Header(Soft Particles HDRP Depth)]
        [Toggle(_SOFTPARTICLES_HDRP_ON)] _SoftParticlesEnabled ("Soft Particles", Float) = 1
        _SoftParticlesNearFadeDistance ("Soft Particles Near Fade", Float) = 0.0
        _SoftParticlesFarFadeDistance ("Soft Particles Far Fade", Float) = 1.0

        [Header(Camera Fading)]
        [Toggle(_CAMERAFADING_HDRP_ON)] _CameraFadingEnabled ("Camera Fading", Float) = 0
        _CameraNearFadeDistance ("Camera Near Fade", Float) = 1.0
        _CameraFarFadeDistance ("Camera Far Fade", Float) = 2.0

        [Header(HDRP Exposure)]
        _ExposureWeight ("Exposure Weight (0 = Constant Unlit, 1 = Pre-Exposed)", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "HDRenderPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend [_SrcBlend] [_DstBlend]
            ColorMask RGB
            Cull [_Cull]
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
            #pragma multi_compile_instancing

            #pragma shader_feature_local_fragment _EMISSION_ON
            #pragma shader_feature_local_fragment _PREMULTIPLY_ALPHA
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON
            #pragma shader_feature_local_fragment _PROCEDURAL_SOFT_CIRCLE
            #pragma shader_feature_local_fragment _SOFTPARTICLES_HDRP_ON
            #pragma shader_feature_local_fragment _CAMERAFADING_HDRP_ON

            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _EmissionColor;
                float _SoftParticlesNearFadeDistance;
                float _SoftParticlesFarFadeDistance;
                float _CameraNearFadeDistance;
                float _CameraFarFadeDistance;
                float _ExposureWeight;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
            #if defined(_FLIPBOOKBLENDING_ON)
                float4 uv0 : TEXCOORD0;
                float animBlend : TEXCOORD1;
            #else
                float2 uv0 : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv0 : TEXCOORD0;
            #if defined(_FLIPBOOKBLENDING_ON)
                float3 uv1AndBlend : TEXCOORD1;
            #endif
                float eyeDepth : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(positionRWS);
                output.eyeDepth = LinearEyeDepth(positionRWS, GetWorldToViewMatrix());
                output.color = input.color;

            #if defined(_FLIPBOOKBLENDING_ON)
                output.uv0 = input.uv0.xy;
                output.uv1AndBlend = float3(input.uv0.zw, input.animBlend);
            #else
                output.uv0 = input.uv0 * _MainTex_ST.xy + _MainTex_ST.zw;
            #endif

                return output;
            }

            float4 SampleParticleTexture(TEXTURE2D_PARAM(tex, samp), Varyings input)
            {
                float4 col = SAMPLE_TEXTURE2D(tex, samp, input.uv0);
            #if defined(_FLIPBOOKBLENDING_ON)
                float4 col2 = SAMPLE_TEXTURE2D(tex, samp, input.uv1AndBlend.xy);
                col = lerp(col, col2, input.uv1AndBlend.z);
            #endif
                return col;
            }

            float GetSceneLinearEyeDepth(float rawDepth)
            {
                if (IsPerspectiveProjection())
                {
                    return LinearEyeDepth(rawDepth, _ZBufferParams);
                }
                else
                {
            #if defined(UNITY_REVERSED_Z)
                    rawDepth = 1.0 - rawDepth;
            #endif
                    return lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
                }
            }

            float4 Frag(Varyings input) : SV_Target0
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float4 texColor = SampleParticleTexture(TEXTURE2D_ARGS(_MainTex, sampler_MainTex), input);

            #if defined(_PROCEDURAL_SOFT_CIRCLE)
                float dist = length(input.uv0 * 2.0 - 1.0);
                float circle = saturate(1.0 - dist);
                circle = circle * circle * (3.0 - 2.0 * circle);
                texColor.a *= circle;
            #endif

                float4 color = texColor * _Color * input.color;
                float fade = 1.0;

            #if defined(_SOFTPARTICLES_HDRP_ON)
                float softRange = _SoftParticlesFarFadeDistance - _SoftParticlesNearFadeDistance;
                if (softRange > 0.0001)
                {
                    float downsample = (_OffScreenRendering > 0) ? _OffScreenDownsampleFactor : 1.0;
                    uint2 pixelCoords = uint2(input.positionCS.xy * downsample);
                    float rawDepth = LoadCameraDepth(pixelCoords);
                    if (!IsSky(rawDepth))
                    {
                        float sceneEyeDepth = GetSceneLinearEyeDepth(rawDepth);
                        float depthDiff = sceneEyeDepth - input.eyeDepth;
                        fade *= saturate((depthDiff - _SoftParticlesNearFadeDistance) / softRange);
                    }
                }
            #endif

            #if defined(_CAMERAFADING_HDRP_ON)
                float camRange = _CameraFarFadeDistance - _CameraNearFadeDistance;
                if (camRange > 0.0001)
                {
                    fade *= saturate((input.eyeDepth - _CameraNearFadeDistance) / camRange);
                }
            #endif

                color.a *= fade;

            #if defined(_EMISSION_ON)
                float3 emission = SampleParticleTexture(TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap), input).rgb;
                color.rgb += emission * _EmissionColor.rgb * fade;
            #endif

                float exposureMult = lerp(1.0, GetCurrentExposureMultiplier(), _ExposureWeight);
                color.rgb *= exposureMult;

            #if defined(_PREMULTIPLY_ALPHA)
                color.rgb *= color.a;
            #endif

                return color;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
