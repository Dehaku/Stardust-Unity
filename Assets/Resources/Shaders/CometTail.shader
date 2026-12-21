// A comet's tail: a long ribbon from the comet, drawn additively. The ribbon is a unit strip (x -0.5..0.5 across, z 0..1 along); this shader
// bends it along the tail's axis and a curve (the dust tail), turns it to face the camera around that axis, and shades it, so the tail looks
// the same from every side with one cheap mesh. Everything comes from the object's position and the properties set each frame by CometView,
// never from a world position kept between frames, so a floating-origin shift changes nothing. WebGL-safe: no compute, no geometry stage.
Shader "Stardust/CometTail"
{
    Properties
    {
        _Color ("Colour", Color) = (0.35, 0.65, 1.0, 1)
        _Axis ("Axis (world, unit)", Vector) = (0, 0, 1, 0)
        _Curve ("Curve (world metres at the tip)", Vector) = (0, 0, 0, 0)
        _Length ("Length", Float) = 300
        _Width ("Width at the head", Float) = 20
        _TipWidth ("Width at the tip (x head)", Float) = 1.0
        _Intensity ("Intensity", Float) = 1.5
        _Falloff ("Fade along", Float) = 1.6
        _Streak ("Streaks", Range(0, 1)) = 0.6
        _Seed ("Seed", Float) = 0
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Tail"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _Axis;
                float4 _Curve;
                float _Length;
                float _Width;
                float _TipWidth;
                float _Intensity;
                float _Falloff;
                float _Streak;
                float _Seed;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 origin = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float t = v.positionOS.z;
                float3 axis = normalize(_Axis.xyz);
                float3 centre = origin + axis * (_Length * t) + _Curve.xyz * (t * t);
                float3 tangent = axis * _Length + _Curve.xyz * (2.0 * t);
                float3 toCamera = _WorldSpaceCameraPos - centre;
                float3 side = cross(tangent, toCamera);
                float sideLength = length(side);
                // Looking straight down the tail the ribbon has no side: any direction square to the axis will do.
                side = sideLength > 1e-4 ? side / sideLength : normalize(cross(axis, float3(0, 1, 0.001)));
                float width = _Width * lerp(1.0, _TipWidth, t);
                float3 wp = centre + side * (v.positionOS.x * width);
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = float2(v.positionOS.x + 0.5, t);
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float vnoise(float2 x)
            {
                float2 i = floor(x);
                float2 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x), lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float across = abs(i.uv.x * 2.0 - 1.0);
                float core = pow(saturate(1.0 - across), 1.8);
                float along = pow(saturate(1.0 - i.uv.y), _Falloff);
                float n = vnoise(float2(i.uv.x * 5.0 + _Seed, i.uv.y * 7.0 - _Time.y * 0.5 + _Seed * 3.1));
                float streak = lerp(1.0, 0.35 + 1.0 * n, _Streak);
                float3 col = _Color.rgb * (core * along * streak * _Intensity);
                return half4(col * _Fade, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
