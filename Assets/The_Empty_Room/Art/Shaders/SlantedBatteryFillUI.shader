Shader "TER/UI/SlantedBatteryFill"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _SpriteUVBounds ("Sprite UV Bounds (uMin, vMin, uMax, vMax)", Vector) = (0.1328125, 0.48425926, 0.28541667, 0.57962963)
        _Cutoff ("Slanted Cutoff", Range(-0.15, 1.15)) = -0.05
        _Slant ("Slant du/dv", Float) = 0.0986
        _DrainFromLeft ("Drain From Left (1=Keep Right, 0=Keep Left)", Float) = 1
        _EdgeSoftness ("Edge Anti-Alias Softness", Range(0.0005, 0.02)) = 0.003

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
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
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;
            float4 _SpriteUVBounds;
            float _Cutoff;
            float _Slant;
            float _DrainFromLeft;
            float _EdgeSoftness;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half4 texCol = tex2D(_MainTex, i.texcoord);

                // Normalize atlas UV back to [0..1] sprite space so sub-sprites clip accurately.
                float2 uvMin = _SpriteUVBounds.xy;
                float2 uvSize = max(_SpriteUVBounds.zw - _SpriteUVBounds.xy, float2(1e-5, 1e-5));
                float2 localUV = (i.texcoord - uvMin) / uvSize;

                // Project pixel onto slanted centerline so the clip edge stays parallel to the diagonal bar gaps.
                float slantedX = localUV.x - (localUV.y - 0.5) * _Slant;
                float soft = max(_EdgeSoftness, 0.0005);

                float keepRightMask = smoothstep(_Cutoff - soft, _Cutoff + soft, slantedX);
                float keepLeftMask = 1.0 - keepRightMask;
                float fillMask = lerp(keepLeftMask, keepRightMask, step(0.5, _DrainFromLeft));

                fixed4 outCol = texCol * i.color;
                outCol.a *= fillMask;

                #ifdef UNITY_UI_CLIP_RECT
                outCol.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                clip(outCol.a - 0.001h);
                return outCol;
            }
            ENDCG
        }
    }
}
