// The warp bubble: a swirling glowing green-and-black sphere, seen from outside or from inside (Cull Off). Simple on purpose (WebGL):
// no compute, no geometry, a few octaves of value noise computed from the OBJECT-space position and time, so a floating-origin shift
// changes nothing. Mostly translucent black with glowing green bands, plus a fresnel rim. _Fade (0..1) scales everything in and out.
Shader "Stardust/WarpBubble"
{
    Properties
    {
        _GlowColor ("Glow colour", Color) = (0.15, 1.0, 0.35, 1)
        _DarkAlpha ("Dark alpha", Range(0, 1)) = 0.42
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Bubble"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GlowColor;
                half _DarkAlpha;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 wpos = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(wpos);
                o.posOS = v.positionOS.xyz * 2.0; // the unit sphere has radius 0.5: this is about -1..1
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetCameraPositionWS() - wpos;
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

            float3 swirl(float3 p, float t)
            {
                // Twist around the Y axis, more at the poles' height, so the bands spiral.
                float a = t * 0.35 + p.y * 1.6;
                float s = sin(a), c = cos(a);
                return float3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float3 p = swirl(i.posOS * 2.2, t);
                float n = vnoise(p + float3(0, -t * 0.6, 0)) * 0.6
                        + vnoise(p * 2.1 + float3(t * 0.4, 0, 0)) * 0.3
                        + vnoise(swirl(p * 4.3, -t * 0.8)) * 0.1;
                // Thin bright bands where the noise crosses a few levels.
                float band = 1.0 - saturate(abs(frac(n * 3.0 + t * 0.15) * 2.0 - 1.0) * 2.2);
                band = band * band;
                float3 nrm = normalize(i.normalWS);
                float3 vw = normalize(i.viewWS);
                float rim = pow(1.0 - saturate(abs(dot(nrm, vw))), 2.5);

                float glow = saturate(band * 0.9 + rim * 0.8);
                float3 col = _GlowColor.rgb * (0.15 + glow * 2.2) + float3(0.1, 0.35, 0.15) * rim;
                float alpha = saturate(_DarkAlpha + band * 0.5 + rim * 0.35);
                // Darkness: where there is no glow, the colour sinks to black.
                col *= glow + 0.05;
                return half4(col, alpha * _Fade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
