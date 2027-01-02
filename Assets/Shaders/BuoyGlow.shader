// The glow of a distant lamp (URP). Always faces the viewer, never gets
// smaller than a dot on the horizon, and carries further through the fog than
// the scene itself, but still fades out in a fog bank.
// The volumetric fog is drawn over everything transparent, so this is drawn
// after it, by the "Glow After Fog" feature on the PC and Mobile renderers.
// Supports single-pass instanced stereo rendering (VR).

Shader "Lighthouse/BuoyGlow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.35, 0.2, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1
        _Size ("Radius (metres)", Float) = 1.1
        _MinimumAngle ("Smallest Radius (fraction of distance)", Range(0, 0.1)) = 0.022
        _FogReach ("Fog Effect (1 = like the scene)", Range(0, 1)) = 0.28
        _Towards ("Shift Towards Viewer (metres)", Float) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        Pass
        {
            Tags { "LightMode" = "AfterFog" }

            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                float _Size;
                float _MinimumAngle;
                float _FogReach;
                float _Towards;
            CBUFFER_END

            struct Attributes
            {
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 offset : TEXCOORD0;
                half strength : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 centre = TransformObjectToWorld(float3(0, 0, 0));
                float3 toViewer = GetCameraPositionWS() - centre;
                float range = max(length(toViewer), 0.01);
                toViewer /= range;

                float3 right = normalize(cross(float3(0, 1, 0), toViewer) + float3(1e-5, 0, 0));
                float3 up = cross(toViewer, right);
                float radius = max(_Size, range * _MinimumAngle);

                output.offset = input.uv * 2 - 1;

                float3 positionWS = centre + toViewer * min(_Towards, range * 0.5)
                    + (right * output.offset.x + up * output.offset.y) * radius;
                output.positionCS = TransformWorldToHClip(positionWS);

                // unity_FogParams.x = density / sqrt(ln 2), for the exp2 fog this scene uses.
                float thickness = unity_FogParams.x * 0.8326 * _FogReach * range;
                output.strength = _Intensity * exp(-thickness * thickness);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half edge = saturate(1 - length(input.offset));
                half halo = edge * edge * edge * 0.45;
                half core = smoothstep(0.80, 0.93, edge);
                half3 colour = _Color.rgb * halo + lerp(_Color.rgb, half3(1, 1, 1), 0.12) * core;
                return half4(colour * input.strength, 0);
            }
            ENDHLSL
        }
    }
}
