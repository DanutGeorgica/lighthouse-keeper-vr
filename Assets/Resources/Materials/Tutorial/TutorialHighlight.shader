// Tutorial highlight for URP.
//
// Drawn on a copy of the target's mesh (see TutorialHighlight.cs), so the
// object's own materials are never changed.
//
// Pass 1 (SRPDefaultUnlit): inverted-hull outline, extruded along the
//                           normals in world space.
// Pass 2 (UniversalForward): additive fresnel rim glow on the surface.
//
// Both passes pulse over time. _Intensity is driven per renderer by a
// MaterialPropertyBlock to fade the highlight in and out.
// Supports single-pass instanced stereo rendering (VR).

Shader "Lighthouse/TutorialHighlight"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.75, 0.25, 1)
        _Intensity ("Intensity (fade)", Range(0, 1)) = 1

        [Header(Outline)]
        _OutlineWidth ("Outline Width (metres)", Range(0, 0.02)) = 0.003
        _OutlineAlpha ("Outline Alpha", Range(0, 1)) = 0.9

        [Header(Rim Glow)]
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.5
        _RimStrength ("Rim Strength", Range(0, 4)) = 1.2
        _BaseFill ("Flat Fill (markers)", Range(0, 1)) = 0

        [Header(Pulse)]
        _PulseSpeed ("Pulse Speed", Range(0, 10)) = 3.5
        _PulseMin ("Pulse Minimum", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Intensity;
            float _OutlineWidth;
            half _OutlineAlpha;
            half _RimPower;
            half _RimStrength;
            half _BaseFill;
            half _PulseSpeed;
            half _PulseMin;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        half Pulse()
        {
            half wave = 0.5h + 0.5h * sin(_Time.y * _PulseSpeed);
            return lerp(_PulseMin, 1.0h, wave);
        }

        ENDHLSL

        // -------------------------------------------------------------
        // OUTLINE (inverted hull)
        // -------------------------------------------------------------
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag
            #pragma multi_compile_instancing

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings OutlineVert(Attributes input)
            {
                OutlineVaryings output = (OutlineVaryings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                positionWS += normalWS * _OutlineWidth;

                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 OutlineFrag(OutlineVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half alpha = _OutlineAlpha * _Intensity * Pulse();
                return half4(_Color.rgb, saturate(alpha));
            }
            ENDHLSL
        }

        // -------------------------------------------------------------
        // RIM GLOW (additive, on the surface)
        // -------------------------------------------------------------
        Pass
        {
            Name "RimGlow"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend One One

            HLSLPROGRAM
            #pragma vertex RimVert
            #pragma fragment RimFrag
            #pragma multi_compile_instancing

            struct RimVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            RimVaryings RimVert(Attributes input)
            {
                RimVaryings output = (RimVaryings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);

                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(positionWS);

                return output;
            }

            half4 RimFrag(RimVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = normalize(input.viewDirWS);

                half facing = saturate(dot(normalWS, viewDirWS));
                half rim = pow(1.0h - facing, _RimPower) * _RimStrength;

                half glow = (rim + _BaseFill) * _Intensity * Pulse();
                return half4(_Color.rgb * glow, 0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
