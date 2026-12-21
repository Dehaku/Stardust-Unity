// The main-menu title: TextMeshPro distance-field text whose letters are filled with a churning star surface (the Sun texture scrolled and
// warped by itself), white-hot toward the letter edges, with an orange outline and a soft corona. Same inputs as TMP's mobile SDF shader.
Shader "Stardust/TitleStar"
{
    Properties
    {
        _FaceColor ("Face Color", Color) = (1,1,1,1)
        _FaceDilate ("Face Dilate", Range(-1,1)) = 0
        _FaceTex ("Plasma Texture", 2D) = "white" {}
        _PlasmaScale ("Plasma Scale", Float) = 0.004

        _OutlineColor ("Outline Color", Color) = (1,0.6,0.15,1)
        _OutlineWidth ("Outline Thickness", Range(0,1)) = 0
        _OutlineSoftness ("Outline Softness", Range(0,1)) = 0

        _GlowColor ("Glow Color", Color) = (1,0.5,0.1,1)
        _GlowOffset ("Glow Offset", Range(-1,1)) = 0
        _GlowInner ("Glow Inner", Range(0,1)) = 0.05
        _GlowOuter ("Glow Outer", Range(0,1)) = 0.5
        _GlowPower ("Glow Power", Range(0,1)) = 0.5

        _WeightNormal ("Weight Normal", Float) = 0
        _WeightBold ("Weight Bold", Float) = 0.5
        _ShaderFlags ("Flags", Float) = 0
        _ScaleRatioA ("Scale RatioA", Float) = 1
        _ScaleRatioB ("Scale RatioB", Float) = 1
        _ScaleRatioC ("Scale RatioC", Float) = 1

        _MainTex ("Font Atlas", 2D) = "white" {}
        _TextureWidth ("Texture Width", Float) = 512
        _TextureHeight ("Texture Height", Float) = 512
        _GradientScale ("Gradient Scale", Float) = 5
        _ScaleX ("Scale X", Float) = 1
        _ScaleY ("Scale Y", Float) = 1
        _PerspectiveFilter ("Perspective Correction", Range(0,1)) = 0.875
        _Sharpness ("Sharpness", Range(-1,1)) = 0

        _VertexOffsetX ("Vertex OffsetX", Float) = 0
        _VertexOffsetY ("Vertex OffsetY", Float) = 0

        _ClipRect ("Clip Rect", Vector) = (-32767, -32767, 32767, 32767)
        _MaskSoftnessX ("Mask SoftnessX", Float) = 0
        _MaskSoftnessY ("Mask SoftnessY", Float) = 0

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _CullMode ("Cull Mode", Float) = 0
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull [_CullMode]
        ZWrite Off
        Lighting Off
        Fog { Mode Off }
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex VertShader
            #pragma fragment PixShader
            #pragma multi_compile __ OUTLINE_ON
            #pragma multi_compile __ GLOW_ON
            #pragma multi_compile __ UNITY_UI_CLIP_RECT
            #pragma multi_compile __ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            sampler2D _FaceTex;
            float _PlasmaScale;
            fixed4 _FaceColor;
            float _FaceDilate;
            fixed4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineSoftness;
            fixed4 _GlowColor;
            float _GlowOffset;
            float _GlowInner;
            float _GlowOuter;
            float _GlowPower;
            float _WeightNormal;
            float _WeightBold;
            float _ScaleRatioA;
            float _GradientScale;
            float _ScaleX;
            float _ScaleY;
            float _PerspectiveFilter;
            float _Sharpness;
            float _VertexOffsetX;
            float _VertexOffsetY;
            float4 _ClipRect;
            float _MaskSoftnessX;
            float _MaskSoftnessY;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;

            struct vertex_t
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
                float4 texcoord0 : TEXCOORD0;
                float2 texcoord1 : TEXCOORD1;
            };

            struct pixel_t
            {
                float4 vertex : SV_POSITION;
                fixed4 faceColor : COLOR;
                fixed4 outlineColor : COLOR1;
                float4 texcoord0 : TEXCOORD0; // atlas UV, mask UV
                float4 param : TEXCOORD1;     // scale, bias - outline, bias + outline, bias
                float4 mask : TEXCOORD2;
                float2 pos : TEXCOORD3;       // position in the text mesh (the plasma is laid out over the whole word)
            };

            pixel_t VertShader(vertex_t input)
            {
                pixel_t output;
                float bold = step(input.texcoord0.w, 0);

                float4 vert = input.vertex;
                vert.x += _VertexOffsetX;
                vert.y += _VertexOffsetY;
                float4 vPosition = UnityObjectToClipPos(vert);

                float2 pixelSize = vPosition.w;
                pixelSize /= float2(_ScaleX, _ScaleY) * abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));

                float scale = rsqrt(dot(pixelSize, pixelSize));
                scale *= abs(input.texcoord0.w) * _GradientScale * (_Sharpness + 1);

                float weight = lerp(_WeightNormal, _WeightBold, bold) / 4.0;
                weight = (weight + _FaceDilate) * _ScaleRatioA * 0.5;

                scale /= 1 + (_OutlineSoftness * _ScaleRatioA * scale);
                float bias = (0.5 - weight) * scale - 0.5;
                float outline = _OutlineWidth * _ScaleRatioA * 0.5 * scale;

                fixed4 faceColor = fixed4(input.color.rgb, input.color.a) * _FaceColor;
                faceColor.rgb *= faceColor.a;

                fixed4 outlineColor = _OutlineColor;
                outlineColor.a *= input.color.a;
                outlineColor.rgb *= outlineColor.a;
                outlineColor = lerp(faceColor, outlineColor, sqrt(min(1.0, (outline * 2))));

                float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
                float2 maskUV = (vert.xy - clampedRect.xy) / (clampedRect.zw - clampedRect.xy);

                output.vertex = vPosition;
                output.faceColor = faceColor;
                output.outlineColor = outlineColor;
                output.texcoord0 = float4(input.texcoord0.x, input.texcoord0.y, maskUV.x, maskUV.y);
                output.param = float4(scale, bias - outline, bias + outline, bias);
                float2 maskSoftness = float2(max(_UIMaskSoftnessX, _MaskSoftnessX), max(_UIMaskSoftnessY, _MaskSoftnessY));
                output.mask = float4(vert.xy * 2 - clampedRect.xy - clampedRect.zw, 0.25 / (0.25 * maskSoftness + pixelSize.xy));
                output.pos = vert.xy;
                return output;
            }

            // A boiling star surface: the texture warped by a slow copy of itself, two layers drifting against each other.
            float3 Plasma(float2 pos)
            {
                float t = _Time.y;
                float2 p = pos * _PlasmaScale;
                float2 w = tex2D(_FaceTex, p * 0.5 + float2(t * 0.011, -t * 0.017)).rg - 0.5;
                float2 q = p + float2(w.y, -w.x) * 0.5;
                float3 s1 = tex2D(_FaceTex, q + float2(t * 0.03, t * 0.012)).rgb;
                float3 s2 = tex2D(_FaceTex, q * 1.8 + float2(-t * 0.022, t * 0.028) + 0.31).rgb;
                float3 s = s1 * 0.6 + s2 * 0.4;
                float heat = dot(s, float3(0.3, 0.5, 0.2));
                float h = saturate(heat);
                float3 col = lerp(float3(0.95, 0.28, 0.03), float3(1.0, 0.62, 0.1), smoothstep(0.15, 0.55, h));
                col = lerp(col, float3(1.0, 0.93, 0.55), smoothstep(0.5, 0.9, h));
                col += smoothstep(0.85, 1.1, heat) * 0.4;
                return col * 1.15;
            }

            fixed4 PixShader(pixel_t input) : SV_Target
            {
                float a = tex2D(_MainTex, input.texcoord0.xy).a;
                float d = a * input.param.x;

                // White-hot toward the letter edge (the star's limb), plasma in the body.
                float depth = saturate((a - 0.5) * 2.2);
                float rim = (1.0 - depth) * (1.0 - depth);
                float3 plasma = lerp(Plasma(input.pos), float3(1.4, 1.3, 1.05), rim * 0.9);
                float fa = input.faceColor.a;
                float4 face = float4(plasma * fa, fa);

                float4 c = face * saturate(d - input.param.w);
                #ifdef OUTLINE_ON
                c = lerp(input.outlineColor, face, saturate(d - input.param.z));
                c *= saturate(d - input.param.y);
                #endif

                #ifdef GLOW_ON
                float g = saturate(a * 2.0 + _GlowOffset);
                float ga = saturate(pow(g, 2.6) * _GlowPower * 1.8) * (1.0 - c.a) * _GlowColor.a * fa;
                c += float4(_GlowColor.rgb * ga, ga);
                #endif

                #if UNITY_UI_CLIP_RECT
                half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                c *= m.x * m.y;
                #endif

                #if UNITY_UI_ALPHACLIP
                clip(c.a - 0.001);
                #endif

                return c;
            }
            ENDCG
        }
    }
}
