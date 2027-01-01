// Dust motes lit by the real lamps (URP, Forward and Forward+).
//
// Each mote adds up the light reaching it, without a surface normal, so it
// glows inside a lamp's cone, takes the lamp's colour and disappears when
// the lamp is off. No textures, no script.
// Supports single-pass instanced stereo rendering (VR).

Shader "Lighthouse/DustMotes"
{
    Properties
    {
        _Brightness ("Brightness", Range(0, 2)) = 0.55
        _Sensitivity ("Light Sensitivity", Range(0, 2)) = 0.3
        _NearFade ("Near Fade (metres, start/end)", Vector) = (0.2, 0.5, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+5"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Brightness;
                half _Sensitivity;
                float4 _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Soft round speck.
                half disc = saturate(1.0 - length(input.uv * 2.0 - 1.0));
                disc *= disc;

                half3 light = 0;

            #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                // LIGHT_LOOP_BEGIN reads these two from "inputData" in Forward+.
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light lamp = GetAdditionalLight(lightIndex, input.positionWS);
                    light += lamp.color * (half)min(lamp.distanceAttenuation, 4.0);
                LIGHT_LOOP_END
            #endif

                // Rolls off, so the 3000-intensity beacon doesn't blow out.
                light = 1.0 - exp(-light * _Sensitivity);

                // No specks popping up right in front of the eyes.
                float eyeDistance = distance(input.positionWS, GetCameraPositionWS());
                half nearFade = smoothstep(_NearFade.x, _NearFade.y, eyeDistance);

                return half4(light * (disc * _Brightness * input.color.a * nearFade), 0);
            }
            ENDHLSL
        }
    }
}
