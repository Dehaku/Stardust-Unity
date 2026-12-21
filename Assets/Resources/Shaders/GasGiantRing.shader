// A faint flat ring round some Hydrogen giants (visual only, GasGiantView): a flat annulus mesh (uv.x is 0 at the inner edge to 1 at the outer) with
// fine radial bands and gaps, lit by the star and shadowed by the giant. Two sided, alpha blended, no depth writes. Positions come from the object's
// matrix (centre and size), so nothing reads an absolute world position.
Shader "Stardust/GasGiantRing"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Ring"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Colour;     // rgb ring colour, a opacity
                float4 _SunDir;     // xyz unit direction to the star, w ambient
                float4 _SunColour;
                float4 _Params;     // x seed, y inner radius, z outer radius (in giant radii)
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 rel : TEXCOORD1; float3 axisWS : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = v.uv;
                float3 centre = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float size = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                // The mesh is built in giant radii, drawn scaled by the giant's radius: this is the point in giant radii from the centre.
                o.rel = (positionWS - centre) / max(size, 1e-3);
                o.axisWS = normalize(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float f = i.uv.x;
                float seed = _Params.x;
                float n = sin(f * 71.0 + seed) * 0.45 + sin(f * 173.0 + seed * 2.3) * 0.3 + sin(f * 29.0 - seed) * 0.25;
                float dens = smoothstep(-0.55, 0.5, n);
                float edgeFade = smoothstep(0.0, 0.08, f) * smoothstep(1.0, 0.85, f);
                float a = _Colour.a * edgeFade * (0.15 + 0.85 * dens);

                // The giant's shadow: does the way to the star from this point pass through the unit sphere?
                float3 L = _SunDir.xyz;
                float t = -dot(i.rel, L);
                float shadow = 1.0;
                if (t > 0.0) shadow = smoothstep(0.96, 1.04, length(i.rel + L * t));
                float face = abs(dot(i.axisWS, L));
                float lit = _SunDir.w + (0.25 + 0.75 * saturate(face * 1.3 + 0.2)) * shadow;
                return float4(_Colour.rgb * _SunColour.rgb * lit, a);
            }
            ENDHLSL
        }
    }
}
