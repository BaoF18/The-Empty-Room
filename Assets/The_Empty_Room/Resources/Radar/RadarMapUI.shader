Shader "TER/UI/RadarMap"
{
    Properties
    {
        [PerRendererData] _MainTex ("Baked Map Texture", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _FloorColor ("Floor Color", Color) = (0.07, 0.34, 0.48, 0.24)
        _StoryFloorColor ("Story Room Color", Color) = (0.14, 0.56, 0.68, 0.34)
        _WallColor ("Wall Color", Color) = (0.48, 0.92, 1.0, 0.95)
        _WallGlowColor ("Wall Glow Color", Color) = (0.15, 0.72, 1.0, 0.45)
        _SweepColor ("Sweep Color", Color) = (0.35, 0.88, 1.0, 0.32)
        _FovColor ("FOV Cone Color", Color) = (0.45, 0.92, 1.0, 0.16)
        _RimColor ("Rim Color", Color) = (0.35, 0.85, 1.0, 0.45)

        // (playerWorldX, playerWorldZ, sinYaw, cosYaw)
        _PlayerParams ("Player Params", Vector) = (0, 0, 0, 1)
        // (mapMinX, mapMinZ, invMapSpanX, invMapSpanZ)
        _MapBounds ("Map Bounds", Vector) = (0, 0, 1, 1)
        // (rangeMeters, edgeFadeStart, sweepSpeed, scanlineStrength)
        _VisualParams ("Visual Params", Vector) = (20, 0.72, 0.28, 0.08)
        // (hasMap, fovHalfAngleCos, fovRadius, wallSweepBoost)
        _OverlayParams ("Overlay Params", Vector) = (0, 0.866, 0.34, 0.65)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "RadarMapPass"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;

            float4 _FloorColor;
            float4 _StoryFloorColor;
            float4 _WallColor;
            float4 _WallGlowColor;
            float4 _SweepColor;
            float4 _FovColor;
            float4 _RimColor;

            float4 _PlayerParams;
            float4 _MapBounds;
            float4 _VisualParams;
            float4 _OverlayParams;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Normalized disc coordinates in [-1, 1] where +Y is forward and +X is right.
                float2 local = (i.texcoord - 0.5) * 2.0;
                float dist = length(local);

                // Smooth circular cutout so map never protrudes outside the radar disc.
                float circleMask = 1.0 - smoothstep(0.965, 1.0, dist);
                if (circleMask <= 0.001)
                    return fixed4(0, 0, 0, 0);

                float rangeMeters = max(0.01, _VisualParams.x);
                float edgeFadeStart = clamp(_VisualParams.y, 0.1, 0.95);
                float sweepSpeed = _VisualParams.z;
                float scanlineStrength = saturate(_VisualParams.w);

                float hasMap = _OverlayParams.x;
                float fovCos = _OverlayParams.y;
                float fovRadius = max(0.01, _OverlayParams.z);
                float wallSweepBoost = _OverlayParams.w;

                // Soft radial falloff toward the radar rim so corridors fade naturally.
                float radialFade = 1.0 - smoothstep(edgeFadeStart, 0.985, dist);

                // Clockwise radar sweep beam (0 = up / +Y).
                float twoPi = 6.2831853;
                float pixelAngle = atan2(local.x, local.y);
                pixelAngle = pixelAngle < 0.0 ? pixelAngle + twoPi : pixelAngle;
                float sweepHead = frac(_Time.y * sweepSpeed) * twoPi;
                float angleBehind = frac((sweepHead - pixelAngle) / twoPi) * twoPi;

                float sweepEnabled = step(0.001, abs(sweepSpeed));
                float sweepTrail = exp(-angleBehind * 3.4) * step(angleBehind, 1.8) * sweepEnabled;
                float sweepLeadingEdge = exp(-angleBehind * 38.0) * sweepEnabled;
                float sweepMask = (sweepTrail * 0.7 + sweepLeadingEdge * 0.65) * smoothstep(0.04, 0.12, dist);

                // Map sampling in world XZ coordinates (sampled unconditionally for clean mip gradients).
                float sinYaw = _PlayerParams.z;
                float cosYaw = _PlayerParams.w;
                float2 rightXZ = float2(cosYaw, -sinYaw);
                float2 forwardXZ = float2(sinYaw, cosYaw);
                float2 worldXZ = _PlayerParams.xy + (local.x * rightXZ + local.y * forwardXZ) * rangeMeters;
                float2 mapUV = (worldXZ - _MapBounds.xy) * _MapBounds.zw;

                float inBounds =
                    step(0.0, mapUV.x) * step(mapUV.x, 1.0) *
                    step(0.0, mapUV.y) * step(mapUV.y, 1.0) *
                    step(0.5, hasMap);

                float4 baked = tex2D(_MainTex, mapUV) * inBounds;
                float floorMask = baked.r;
                float storyMask = baked.g;
                float wallCore = baked.b;
                float wallHalo = baked.a;

                float3 outRgb = float3(0.0, 0.0, 0.0);
                float outAlpha = 0.0;

                // Subtle floor tint (distinct tint for story rooms).
                float4 floorCol = lerp(_FloorColor, _StoryFloorColor, storyMask);
                float floorA = floorMask * floorCol.a * radialFade;
                outRgb = floorCol.rgb;
                outAlpha = floorA;

                // Soft glowing halo around walls, brightened as the sweep passes.
                float sweepBoost = 1.0 + sweepTrail * wallSweepBoost;
                float haloA = wallHalo * _WallGlowColor.a * radialFade * sweepBoost;
                float3 haloRgb = _WallGlowColor.rgb * sweepBoost;
                outRgb = lerp(outRgb, haloRgb, saturate(haloA / max(0.0001, outAlpha + haloA)));
                outAlpha = saturate(outAlpha + haloA * (1.0 - outAlpha));

                // Crisp anti-aliased wall core on top.
                float wallA = wallCore * _WallColor.a * radialFade;
                float3 wallRgb = _WallColor.rgb * (1.0 + sweepTrail * wallSweepBoost * 0.55);
                outRgb = lerp(outRgb, wallRgb, wallA);
                outAlpha = saturate(outAlpha + wallA * (1.0 - outAlpha));

                // Player forward FOV wedge near the center.
                if (dist > 0.02 && dist < fovRadius)
                {
                    float forwardDot = local.y / max(0.0001, dist);
                    float coneAngular = smoothstep(fovCos - 0.05, fovCos + 0.04, forwardDot);
                    float coneRadial = (1.0 - smoothstep(fovRadius * 0.25, fovRadius, dist)) * smoothstep(0.02, 0.08, dist);
                    float fovA = coneAngular * coneRadial * _FovColor.a;
                    outRgb = lerp(outRgb, _FovColor.rgb, saturate(fovA / max(0.0001, outAlpha + fovA)));
                    outAlpha = saturate(outAlpha + fovA * (1.0 - outAlpha));
                }

                // Radar sweep glow overlay.
                float sweepA = sweepMask * _SweepColor.a * (1.0 - smoothstep(0.88, 0.985, dist));
                outRgb += _SweepColor.rgb * sweepA;
                outAlpha = saturate(outAlpha + sweepA * (1.0 - outAlpha));

                // Subtle hairline circular rim.
                float rimBand = smoothstep(0.955, 0.975, dist) * (1.0 - smoothstep(0.982, 0.996, dist));
                float rimA = rimBand * _RimColor.a;
                outRgb = lerp(outRgb, _RimColor.rgb, rimA);
                outAlpha = saturate(outAlpha + rimA * (1.0 - outAlpha));

                // Subtle horizontal CRT scanlines.
                float scan = 1.0 - scanlineStrength * (0.5 + 0.5 * sin(i.texcoord.y * 220.0));
                outRgb *= scan;

                fixed4 color = fixed4(outRgb, outAlpha * circleMask) * i.color;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
