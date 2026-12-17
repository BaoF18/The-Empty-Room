Shader "TER/UI/ChromaKeyRawImage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ChromaThreshold ("Green Dominance Threshold", Range(0.02, 0.5)) = 0.14
        _ChromaSmoothness ("Edge Smoothness", Range(0.01, 0.4)) = 0.10
        _SpillSuppression ("Green Spill Suppression", Range(0.0, 1.0)) = 0.75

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
            float _ChromaThreshold;
            float _ChromaSmoothness;
            float _SpillSuppression;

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
                half4 col = tex2D(_MainTex, i.texcoord);

                // Exposure-invariant green dominance key works across HDRP R11G11B10 and R16G16B16A16 buffers.
                half maxRB = max(col.r, col.b);
                half greenDominance = col.g - maxRB;
                half keyMask = smoothstep(_ChromaThreshold, _ChromaThreshold + _ChromaSmoothness, greenDominance);
                half alpha = col.a * (1.0h - keyMask);

                // Reduce green edge halo on anti-aliased silhouettes.
                if (greenDominance > 0.0h)
                {
                    col.g = lerp(col.g, maxRB, _SpillSuppression * saturate(greenDominance * 4.0h));
                }

                fixed4 outCol = fixed4(col.rgb * i.color.rgb, alpha * i.color.a);

                #ifdef UNITY_UI_CLIP_RECT
                outCol.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                clip(outCol.a - 0.01h);
                return outCol;
            }
            ENDCG
        }
    }
}

