// Green phosphor radar screen (URP, unlit).
//
// Screen coordinates are computed from the fragment's world position and
// the screen frame supplied by RadarDisplay.cs (_ScreenCenter, _ScreenRight,
// _ScreenUp, _ScreenRadius), so the mesh's UV layout does not matter.
//
// x/y: -1..1 across the screen, y = up the screen.
// Angles are measured clockwise from the top of the screen.
//
// Supports single-pass instanced stereo rendering (VR).

Shader "Lighthouse/RadarScreen"
{
    Properties
    {
        [HDR] _PhosphorColor ("Phosphor Colour", Color) = (0.25, 1.6, 0.45, 1)
        _GlassColor ("Glass Colour", Color) = (0.008, 0.022, 0.012, 1)

        [Header(Grid)]
        _RingStrength ("Range Ring Strength", Range(0, 1)) = 0.16
        _TickStrength ("Bearing Tick Strength", Range(0, 1)) = 0.28
        _NorthStrength ("North Mark Strength", Range(0, 2)) = 0.9

        [Header(Sweep)]
        _SweepStrength ("Sweep Line Strength", Range(0, 2)) = 1.0
        _TrailStrength ("Sweep Trail Strength", Range(0, 1)) = 0.22
        _TrailLength ("Sweep Trail Falloff", Range(0.5, 10)) = 2.5

        [Header(Echoes)]
        _BoatSize ("Boat Echo Size", Range(0.005, 0.1)) = 0.032
        _ObstacleSize ("Obstacle Echo Size", Range(0.005, 0.1)) = 0.026
        _BoatStrength ("Boat Echo Strength", Range(0, 3)) = 1.5
        _ObstacleStrength ("Obstacle Echo Strength", Range(0, 3)) = 0.55

        [Header(Echo Trails)]
        _EchoTrailStrength ("Echo Trail Strength", Range(0, 2)) = 0.8
        _EchoTrailSize ("Echo Trail Size (x boat size)", Range(0.2, 1)) = 0.6

        [Header(Noise)]
        _NoiseStrength ("Noise Strength", Range(0, 0.2)) = 0.035

        // Driven by RadarDisplay every frame.
        [HideInInspector] _ScreenCenter ("Screen Centre", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ScreenRight ("Screen Right", Vector) = (1, 0, 0, 0)
        [HideInInspector] _ScreenUp ("Screen Up", Vector) = (0, 1, 0, 0)
        [HideInInspector] _ScreenRadius ("Screen Radius", Float) = 0.1
        [HideInInspector] _SweepAngle ("Sweep Angle", Float) = 0
        [HideInInspector] _NorthAngle ("North Angle", Float) = 0
        [HideInInspector] _RingSpacing ("Ring Spacing", Float) = 0.125
        [HideInInspector] _Power ("Power", Float) = 0
        [HideInInspector] _EchoFade ("Echo Fade", Float) = 1.6
        [HideInInspector] _TrailFade ("Echo Trail Fade", Float) = 15
        [HideInInspector] _BlipCount ("Blip Count", Int) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "RadarScreen"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Must match MaxBlips in RadarDisplay.cs.
            #define MAX_BLIPS 64
            #define RADAR_TWO_PI 6.28318530718
            // Maximum range is drawn at this fraction of the screen radius,
            // just inside the rim ring at 0.965.
            #define SCOPE_RADIUS 0.95

            CBUFFER_START(UnityPerMaterial)
                half4 _PhosphorColor;
                half4 _GlassColor;
                half _RingStrength;
                half _TickStrength;
                half _NorthStrength;
                half _SweepStrength;
                half _TrailStrength;
                half _TrailLength;
                half _BoatSize;
                half _ObstacleSize;
                half _BoatStrength;
                half _ObstacleStrength;
                half _NoiseStrength;
                half _EchoTrailStrength;
                half _EchoTrailSize;
                float4 _ScreenCenter;
                float4 _ScreenRight;
                float4 _ScreenUp;
                float _ScreenRadius;
                float _SweepAngle;
                float _NorthAngle;
                float _RingSpacing;
                float _Power;
                float _EchoFade;
                float _TrailFade;
                int _BlipCount;
            CBUFFER_END

            // xy = position (-1..1), z = age in seconds, w = 1 boat / 0 obstacle
            float4 _Blips[MAX_BLIPS];

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);

                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(443.897, 441.423));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            // Angle clockwise from the top of the screen, 0..2pi.
            float ScreenAngle(float2 p)
            {
                float angle = atan2(p.x, p.y);
                return angle < 0.0 ? angle + RADAR_TWO_PI : angle;
            }

            // Shortest angular distance between two angles.
            float AngleDistance(float a, float b)
            {
                float d = abs(a - b);
                return min(d, RADAR_TWO_PI - d);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 offset = input.positionWS - _ScreenCenter.xyz;
                float2 p = float2(
                    dot(offset, _ScreenRight.xyz),
                    dot(offset, _ScreenUp.xyz)
                ) / max(_ScreenRadius, 1e-5);

                float r = length(p);
                float angle = ScreenAngle(p);

                // Plotting area: the full range fits just inside the rim.
                // pc / rc are in range units (1 = maximum range).
                float2 pc = p / SCOPE_RADIUS;
                float rc = r / SCOPE_RADIUS;

                // Pixel size in screen units, for anti-aliased lines.
                float px = max(fwidth(r), 1e-4);

                float phosphor = 0.0;

                // -----------------------------------------------------
                // RANGE RINGS (fixed real distance apart)
                // -----------------------------------------------------
                float ringPhase = rc / max(_RingSpacing, 1e-3);
                float ringDistance =
                    abs(frac(ringPhase + 0.5) - 0.5) * _RingSpacing * SCOPE_RADIUS;
                float ring = 1.0 - smoothstep(px * 0.5, px * 1.5, ringDistance);
                ring *= step(_RingSpacing * 0.5, rc) * step(rc, 1.005);
                phosphor += ring * _RingStrength;

                // Outer rim ring.
                float rim = 1.0 - smoothstep(px * 0.5, px * 1.8, abs(r - 0.965));
                phosphor += rim * _RingStrength * 1.5;

                // -----------------------------------------------------
                // BEARING TICKS (every 30 degrees, near the rim)
                // -----------------------------------------------------
                float tickStep = RADAR_TWO_PI / 12.0;
                float tickAngle = abs(frac(angle / tickStep + 0.5) - 0.5) * tickStep;
                float tick = 1.0 - smoothstep(px * 0.6, px * 1.6, tickAngle * r);
                tick *= step(0.91, r) * step(r, 0.965);
                phosphor += tick * _TickStrength;

                // -----------------------------------------------------
                // NORTH MARK (a wedge pointing inward from the rim)
                // -----------------------------------------------------
                float northDistance = AngleDistance(angle, _NorthAngle) * r;
                float wedgeWidth = saturate((r - 0.86) / 0.11) * 0.035;
                float north = 1.0 - smoothstep(wedgeWidth, wedgeWidth + px * 1.5, northDistance);
                north *= step(0.86, r) * step(r, 0.97);
                phosphor += north * _NorthStrength;

                // -----------------------------------------------------
                // SWEEP LINE AND AFTERGLOW
                // -----------------------------------------------------
                // How far behind the sweep this fragment is (0..2pi).
                float behind = _SweepAngle - angle;
                behind = behind < 0.0 ? behind + RADAR_TWO_PI : behind;

                float lineWidth = px * 1.2 / max(r, 1e-3);
                float sweepLine = 1.0 - smoothstep(0.0, lineWidth, behind);
                sweepLine += 1.0 - smoothstep(0.0, lineWidth, RADAR_TWO_PI - behind);

                float trail = exp(-behind * _TrailLength);

                float insideScope = step(rc, 1.0);
                phosphor += (sweepLine * _SweepStrength + trail * _TrailStrength) * insideScope;

                // -----------------------------------------------------
                // ECHOES
                // -----------------------------------------------------
                float echoes = 0.0;

                for (int i = 0; i < MAX_BLIPS; i++)
                {
                    if (i >= _BlipCount)
                        break;

                    float4 blip = _Blips[i];

                    // w: 0 = obstacle, 1 = boat, 2..3 = echo trail dot
                    // (the fraction is that dot's strength).
                    float isTrail = step(1.5, blip.w);
                    float isBoat = saturate(blip.w) * (1.0 - isTrail);
                    float trailWeight = saturate(blip.w - 2.0);

                    float size = lerp(_ObstacleSize, _BoatSize, isBoat);
                    size = lerp(size, _BoatSize * _EchoTrailSize, isTrail);

                    float strength = lerp(_ObstacleStrength, _BoatStrength, isBoat);
                    strength = lerp(strength, _EchoTrailStrength * trailWeight, isTrail);

                    // Current echoes fade quickly between sweeps, trail
                    // dots fade slowly over several sweeps.
                    float fadeTime = lerp(_EchoFade, _TrailFade, isTrail);
                    float fade = exp(-blip.z / max(fadeTime, 0.01));

                    float2 delta = pc - blip.xy;
                    float falloff = exp(-dot(delta, delta) / (size * size));

                    echoes += falloff * fade * strength;
                }

                phosphor += echoes * insideScope;

                // Centre mark (the lighthouse).
                phosphor += exp(-r * r / 0.0006) * 0.45;

                // -----------------------------------------------------
                // NOISE AND POWER
                // -----------------------------------------------------
                float noise = Hash(p * 240.0 + frac(_Time.y * 7.3) * 31.0);
                phosphor += (noise - 0.5) * _NoiseStrength * insideScope;

                // Warming up: the picture grows out of a bright centre.
                float power = saturate(_Power);
                float warmGlow = exp(-r * r / max(power * power * 0.6, 1e-4));
                phosphor *= power * lerp(warmGlow, 1.0, power);

                // Vignette towards the curved edge of the tube.
                float vignette = 1.0 - smoothstep(0.75, 1.02, r) * 0.6;

                half3 color = _GlassColor.rgb * vignette +
                              _PhosphorColor.rgb * max(phosphor, 0.0) * vignette;

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
