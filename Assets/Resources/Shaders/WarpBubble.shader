// The warp bubble: an OPAQUE alien void. A near-black churning sphere with glowing green veins that crawl and branch (domain-warped,
// ridged noise in two layers at different depths, parallax-shifted along the view direction so it reads as deep), travelling pulses,
// flickering sparks and a green fresnel rim. HDR emission (above 1) so bloom picks it up. Seen from outside or inside (Cull Off, ZWrite On,
// opaque queue: nothing shows through it). _Fade (0..1) dissolves it in and out: noise-thresholded clip() with a glowing green edge.
// Simple on purpose (WebGL): a handful of value-noise calls from the OBJECT-space position and time, so a floating-origin shift changes
// nothing.
Shader "Stardust/WarpBubble"
{
    Properties
    {
        _GlowColor ("Glow colour", Color) = (0.1, 1.0, 0.3, 1)
        _Intensity ("Glow intensity (HDR)", Range(0.5, 8)) = 3
        _Fade ("Dissolve (0 gone, 1 solid)", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Bubble"
            Tags { "LightMode"="UniversalForward" }
            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GlowColor;
                half _Intensity;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
                float3 viewOS : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 wpos = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(wpos);
                o.posOS = v.positionOS.xyz * 2.0; // the unit sphere has radius 0.5: this is about -1..1
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 vw = GetCameraPositionWS() - wpos;
                o.viewWS = vw;
                o.viewOS = TransformWorldToObjectDir(vw);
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

            // Thin bright filaments: where the (domain-warped) noise crosses 0.5, <width> wide in noise units (value noise sits near 0.5
            // over much of its range, so a ridge from 1 - |2n - 1| would light nearly everything: measure the distance from 0.5 instead).
            float veins(float3 p, float t, float width)
            {
                float3 w = float3(vnoise(p * 0.9 + float3(0, t * 0.11, 0)),
                                  vnoise(p * 0.9 + float3(5.2, 0, t * 0.09)),
                                  vnoise(p * 0.9 + float3(t * 0.07, 9.1, 3.3)));
                p += (w - 0.5) * 1.8;
                float n = vnoise(p * 1.7 + float3(0, t * 0.05, 0)) * 0.7 + vnoise(p * 3.9 - float3(t * 0.08, 0, 0)) * 0.3;
                float l = saturate(1.0 - abs(n - 0.5) / width);
                return l * l * l;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float3 nrm = normalize(i.normalWS);
                float3 vw = normalize(i.viewWS);
                float3 vo = normalize(i.viewOS);
                float ndv = abs(dot(nrm, vw));
                float rim = pow(1.0 - saturate(ndv), 6.0);

                // Two layers at different depths: the far one shifts against the view direction, so the surface seems to have depth.
                float3 p = i.posOS;
                float vNear = veins(p * 2.0, t, 0.022);
                float vFar = veins((p - vo * 0.35) * 1.3 + 7.0, t * 0.7, 0.03);
                float v = saturate(vNear + vFar * 0.3);

                // Slow dark churn: faint green glow in the voids so it is never flat black.
                float churn = vnoise(p * 1.4 + float3(0, -t * 0.15, t * 0.1));
                float mist = churn * churn * 0.01;

                // Pulses sweep across the surface and light the veins as they pass.
                float wave = sin(dot(p, float3(0.7, 0.5, 0.3)) * 3.5 - t * 1.6 + churn * 2.0);
                float pulse = pow(saturate(wave), 10.0);

                // Sparks: small cells that flicker on and off.
                float3 sc = p * 9.0;
                float sh = hash(floor(sc) + floor(t * 3.0));
                float spark = step(0.985, sh) * saturate(1.0 - length(frac(sc) - 0.5) * 2.2) * v;

                // Dissolve in/out: threshold a noise field against _Fade. The edge of the hole burns green.
                float dn = vnoise(p * 3.0 + float3(0, t * 0.2, 0)) * 0.65 + vnoise(p * 7.0) * 0.35;
                float keep = dn + 0.01 - (1.0 - _Fade) * 1.2;
                clip(keep);
                float edge = (1.0 - saturate(keep / 0.14)) * saturate((1.0 - _Fade) * 20.0);

                float glow = v * (0.6 + pulse * 1.8) + rim * 0.3 + spark * 2.5 + mist + edge * 2.5;
                float3 green = _GlowColor.rgb * _Intensity;
                // Hot cores shift toward a pale mint, the way a bright filament would.
                float3 col = green * glow + float3(0.35, 0.55, 0.4) * v * v * pulse * _Intensity * 0.5;
                col += float3(0.0, 0.004, 0.002); // true near-black base
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
