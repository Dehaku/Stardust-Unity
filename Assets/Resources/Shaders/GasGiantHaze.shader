// The glow of a gas giant's atmosphere seen from outside (GasGiantView): a sphere out at the top of the atmosphere whose fragments glow by how
// far their sight line passes above the cloud tops (brightest at the limb, fading to nothing at the atmosphere's top), tinted by the band colours and
// lit by the star. It draws nothing where the sight line meets the planet (the planet's own shader has its rim). Premultiplied alpha, no depth writes.
// The centre and size come from the object's matrix, so nothing reads an absolute world position. _Params.x is the shell's radius in planet radii.
Shader "Stardust/GasGiantHaze"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Haze"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Haze;       // rgb colour, a strength
                float4 _SunDir;     // xyz unit direction to the star, w ambient
                float4 _SunColour;
                float4 _Params;     // x shell radius in planet radii
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 cam = _WorldSpaceCameraPos;
                float3 centre = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float shell = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                float S = max(1.01, _Params.x);
                float R = shell / S;
                float3 rd = normalize(i.positionWS - cam);
                float3 oc = centre - cam;
                float tc = dot(oc, rd);
                float3 closest = cam + rd * tc;
                float3 off = closest - centre;
                float b = length(off) / R;
                if (b < 1.0 || tc < 0.0) return float4(0, 0, 0, 0);
                float g = saturate(1.0 - (b - 1.0) / (S - 1.0));
                float glow = g * g * g;
                float3 dirC = off / max(1e-4, length(off));
                float lit = saturate(dot(dirC, _SunDir.xyz) * 0.8 + 0.35) + _SunDir.w;
                float a = glow * _Haze.a;
                float3 col = _Haze.rgb * (0.15 + lit) * _SunColour.rgb;
                return float4(col * a, a * 0.55);
            }
            ENDHLSL
        }
    }
}
