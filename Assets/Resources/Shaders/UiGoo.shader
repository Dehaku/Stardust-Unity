// Organic Goo on a uGUI Image: the warp's look (near-black with glowing green veins that crawl and branch, pulses, a few sparks),
// flattened to 2D. Same recipe as WarpBubble (domain-warped value noise, thin bright filaments) but from the screen position and time, so a
// grid of squares reads as one churning surface. The Image's sprite (_MainTex) and vertex alpha shape it (rounded corners, dimming).
// Simple on purpose (WebGL): a handful of value-noise calls. Supports Mask/RectMask2D like the stock UI shader.
Shader "Stardust/UiGoo"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _GlowColor ("Glow colour", Color) = (0.12, 1.0, 0.28, 1)
        _Intensity ("Glow intensity", Range(0.5, 3)) = 1.15
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" "RenderPipeline"="UniversalPipeline" }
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
            Name "Goo"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GlowColor;
                half _Intensity;
                float4 _ClipRect;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 world : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.world = v.positionOS;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            float hash(float3 p)
            {
                p = frac(p * 0.3183099 + float3(0.1, 0.2, 0.3));
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float vnoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(hash(i), hash(i + float3(1, 0, 0)), f.x);
                float b = lerp(hash(i + float3(0, 1, 0)), hash(i + float3(1, 1, 0)), f.x);
                float c = lerp(hash(i + float3(0, 0, 1)), hash(i + float3(1, 0, 1)), f.x);
                float d = lerp(hash(i + float3(0, 1, 1)), hash(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            // Thin bright filaments where the domain-warped noise crosses 0.5 (see WarpBubble).
            float veins(float3 p, float t, float width)
            {
                float3 w = float3(vnoise(p * 0.9 + float3(0, t * 0.11, 0)),
                                  vnoise(p * 0.9 + float3(5.2, 0, t * 0.09)),
                                  vnoise(p * 0.9 + float3(t * 0.07, 9.1, 3.3)));
                p += (w - 0.5) * 1.8;
                float n = vnoise(p * 1.7 + float3(0, t * 0.05, 0)) * 0.7 + vnoise(p * 3.9 - float3(t * 0.08, 0, 0)) * 0.3;
                float l = saturate(1.0 - abs(n - 0.5) / width);
                return l * l;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 sprite = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float t = _Time.y * 1.6;
                float2 sp = i.positionCS.xy * 0.045; // screen pixels: one surface across all the squares
                float3 p = float3(sp, 0.0);
                float v = saturate(veins(p, t, 0.09) + veins(p * 0.6 + 7.0, t * 0.7, 0.12) * 0.5);
                float churn = vnoise(p * 0.7 + float3(0, -t * 0.15, t * 0.1));
                float wave = sin(dot(sp, float2(0.7, 0.5)) * 1.2 - t * 1.6 + churn * 2.0);
                float pulse = pow(saturate(wave), 8.0);
                float glow = v * (0.55 + pulse * 1.2) + churn * churn * 0.07;
                float3 col = _GlowColor.rgb * _Intensity * glow + float3(0.35, 0.55, 0.4) * v * v * pulse * 0.4;
                col += float3(0.0, 0.025, 0.008); // near-black base with a green cast
                half4 c = half4(col, 1.0) * half4(1, 1, 1, sprite.a) ;
                c.a *= i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                float2 inside = step(_ClipRect.xy, i.world.xy) * step(i.world.xy, _ClipRect.zw);
                c.a *= inside.x * inside.y;
                #endif
                clip(c.a - 0.001);
                return c;
            }
            ENDHLSL
        }
    }
}
