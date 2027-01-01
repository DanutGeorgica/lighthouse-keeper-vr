// Rain on the window panes: small drops that gather and dry, and larger
// ones that run down leaving a trail. Drawn on a second copy of the glass
// mesh (see RainOnGlass.cs); _Wetness fades it with the weather.
//
// Procedural, in metres across the pane, so it needs no textures or UVs,
// and no screen copy for refraction (too expensive on Quest): each drop is
// shaded like a tiny upside-down lens instead - bright below, dark above.
// Supports single-pass instanced stereo rendering (VR).

Shader "Lighthouse/RainOnGlass"
{
    Properties
    {
        _Wetness ("Wetness", Range(0, 1)) = 1
        _SkyColor ("Drop Light Side", Color) = (0.72, 0.8, 0.95, 1)
        _GroundColor ("Drop Dark Side", Color) = (0.02, 0.03, 0.05, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.75
        _DropCell ("Drop Spacing (metres)", Range(0.01, 0.06)) = 0.024
        _StreakSpacing ("Streak Spacing (metres)", Range(0.03, 0.3)) = 0.06
        _StreakSpeed ("Streak Speed (metres/second)", Range(0, 0.5)) = 0.09
        _FadeDistance ("Fade Out Distance (metres, start/end)", Vector) = (6, 12, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+2"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Wetness;
                half4 _SkyColor;
                half4 _GroundColor;
                half _Opacity;
                float _DropCell;
                float _StreakSpacing;
                float _StreakSpeed;
                float4 _FadeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float3 Hash3(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yxz + 33.33);
                return frac((q.xxy + q.yzz) * q.zyx);
            }

            // d = position inside the drop (-1..1), radius and pixel in metres.
            // Returns the shade (0 dark, 1 light) and the coverage.
            float2 ShadeDrop(float2 d, float radius, float pixel)
            {
                float r = length(d);
                float edge = clamp(pixel / max(radius, 1e-5), 0.08, 1.0);
                float cover = 1.0 - smoothstep(1.0 - edge, 1.0, r);

                // Smaller than a pixel: fade instead of sparkling.
                cover *= saturate(radius * 1.5 / pixel);

                // Clear middle, denser rim.
                cover *= lerp(0.45, 1.0, r * r);

                float shade = saturate(0.5 - d.y * 0.6);
                float glint = 1.0 - smoothstep(0.1, 0.3, length(d - float2(-0.35, 0.42)));
                return float2(saturate(shade + glint), max(cover, glint * cover * 1.5));
            }

            float2 RestingDrops(float2 p, float pixel)
            {
                // Shift each column up by its own amount, so no rows show.
                p.y += Hash3(float2(floor(p.x / _DropCell), 5.0)).x * _DropCell;
                float2 cell = floor(p / _DropCell);
                float3 seed = Hash3(cell + 17.0);

                // Every drop forms, sits a while and dries, then comes back elsewhere.
                float age = _Time.y * lerp(0.03, 0.08, seed.x) + seed.y * 7.0;
                float3 h = Hash3(cell + floor(age) * 13.7);
                float life = frac(age);

                float radius = _DropCell * lerp(0.1, 0.36, h.z * h.z);
                radius *= smoothstep(0.0, 0.08, life) * (1.0 - smoothstep(0.75, 1.0, life));
                radius *= step(seed.z, _Wetness * 0.75);

                float2 centre = (cell + lerp(0.36, 0.64, h.xy)) * _DropCell;
                return radius > 1e-5
                    ? ShadeDrop((p - centre) / radius, radius, pixel)
                    : float2(0, 0);
            }

            float2 RunningDrops(float2 p, float pixel)
            {
                const float run = 1.1; // metres between drops in one column

                float column = floor(p.x / _StreakSpacing);
                float3 c = Hash3(float2(column, 3.0));

                // Stop-and-go: always downwards, never at a steady speed.
                float t = _Time.y * lerp(0.6, 1.4, c.x) + c.y * 50.0;
                float fallen = _StreakSpeed * (t + 0.85 * sin(t * 1.1) / 1.1);

                float y = (p.y + fallen) / run + c.z;
                float index = floor(y);
                float3 h = Hash3(float2(column, index + 91.0));

                if (h.x > _Wetness * 0.8)
                    return float2(0, 0);

                // The path wanders with the pane, so the trail stays where the drop ran.
                float wander = sin(p.y * 17.0 + c.y * 40.0) * 0.0035 + sin(p.y * 6.3 + c.x * 20.0) * 0.006;
                float x = p.x - (column + lerp(0.3, 0.7, h.y)) * _StreakSpacing - wander;
                float above = (frac(y) - 0.15) * run; // metres above the drop

                float radius = lerp(0.0035, 0.006, h.z);
                float2 drop = ShadeDrop(float2(x / radius, above / (radius * 1.5)), radius, pixel);

                // Trail: thins out and breaks into beads on the way up.
                float trailLength = lerp(0.2, 0.6, h.y);
                float up = saturate(above / trailLength);
                float width = radius * 0.55 * (1.0 - up * 0.7);
                float beads = lerp(1.0, smoothstep(0.1, 0.7, sin(p.y * 330.0 + c.z * 9.0) * 0.5 + 0.5), up);
                float side = x / width;
                float trail = step(0.0, above) * step(above, trailLength)
                    * (1.0 - smoothstep(1.0 - clamp(pixel / width, 0.3, 1.0), 1.0, abs(side)))
                    * saturate(width * 2.0 / pixel) * beads * (1.0 - up) * 0.9;

                return drop.y > trail ? drop : float2(saturate(0.7 + side * 0.5), trail);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 normal = normalize(input.normalWS);
                clip(0.5 - abs(normal.y)); // only the panes, not their edges

                // Position on the pane in metres: across and up.
                float3 across = normalize(cross(float3(0, 1, 0), normal));
                float2 p = float2(dot(input.positionWS, across) + 20.0, input.positionWS.y);
                float2 dp = fwidth(p);
                float pixel = max(max(dp.x, dp.y), 1e-5);

                float2 resting = RestingDrops(p, pixel);
                float2 running = RunningDrops(p, pixel);
                float2 drop = running.y > resting.y ? running : resting;

                float eyeDistance = distance(input.positionWS, GetCameraPositionWS());
                float fade = 1.0 - smoothstep(_FadeDistance.x, _FadeDistance.y, eyeDistance);

                half3 color = lerp(_GroundColor.rgb, _SkyColor.rgb, drop.x);
                return half4(color, saturate(drop.y) * _Opacity * fade);
            }
            ENDHLSL
        }
    }
}
