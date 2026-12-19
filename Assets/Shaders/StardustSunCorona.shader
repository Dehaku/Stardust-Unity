// A star's corona (SunView): an additive camera-facing quad, a few star radii across, glowing out from the star's edge with soft rays that
// breathe slowly. Computed from the quad's own uv, no texture. It sits at the star's centre depth, so the star's sphere (nearer) hides its
// middle and anything nearer than the star hides it as it should. _Radii is the quad's half width in star radii.
Shader "Stardust/SunCorona"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.88, 0.62, 1)
        _Intensity ("HDR intensity", Float) = 1.2
        _Radii ("Quad half width in star radii", Float) = 4
        _Seed ("Seed", Float) = 0
        _Falloff ("Falloff", Float) = 3.2
        _RayAmount ("Ray amount", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Corona"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _Radii;
                float _Seed;
                float _Falloff;
                float _RayAmount;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * 2.0 - 1.0;
                return o;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float Value(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1, 0, 0)), f.x), lerp(Hash31(i + float3(0, 1, 0)), Hash31(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash31(i + float3(0, 0, 1)), Hash31(i + float3(1, 0, 1)), f.x), lerp(Hash31(i + float3(0, 1, 1)), Hash31(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.uv) * _Radii;                       // distance from the centre in star radii
                if (r < 0.98 || r >= _Radii) return half4(0, 0, 0, 0);
                float edge = saturate(1.0 - (r - 1.0) / (_Radii - 1.0)); // 1 at the star's edge, 0 at the quad's
                float glow = exp(-(r - 1.0) * _Falloff) * 1.4 + edge * edge * 0.06;
                // Rays: noise round the circle (as a point on a ring, so it wraps), slowly breathing, longer rays further out.
                float ang = atan2(i.uv.y, i.uv.x);
                float3 ring = float3(cos(ang), sin(ang), 0.0) * 3.0;
                float t = _Time.y * 0.05;
                float rays = Value(ring + float3(_Seed, _Seed * 0.5, t)) * 0.65 + Value(ring * 2.7 + float3(0, _Seed, -t * 1.6)) * 0.35;
                float rayMask = saturate(edge * 1.4) * _RayAmount;
                float ray = rays * rayMask * pow(edge, 1.3) * 1.5;
                float fadeIn = smoothstep(0.98, 1.08, r);              // no hard line where the sphere's edge sits
                float v = (glow + ray) * fadeIn * edge;
                return half4(_Color.rgb * v * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
