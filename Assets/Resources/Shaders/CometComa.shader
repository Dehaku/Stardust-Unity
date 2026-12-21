// A comet's coma: a soft glowing disc that always faces the camera, drawn additively around the comet's position (the object's translation,
// set by CometView every frame from the comet's galactic position). WebGL-safe: a quad and a few maths per pixel.
Shader "Stardust/CometComa"
{
    Properties
    {
        _Color ("Colour", Color) = (0.75, 0.9, 1.0, 1)
        _Radius ("Radius (metres)", Float) = 30
        _Intensity ("Intensity", Float) = 1.6
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Coma"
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
                float _Radius;
                float _Intensity;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 origin = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                // The quad is -0.5..0.5, so twice the radius makes it reach the radius from the centre.
                float3 wp = origin + (right * v.positionOS.x + up * v.positionOS.y) * (_Radius * 2.0);
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.uv * 2.0 - 1.0);
                if (r >= 1.0) return half4(0, 0, 0, 1);
                float halo = exp(-r * r * 5.0);
                float core = pow(saturate(1.0 - r), 6.0);
                float3 col = _Color.rgb * (halo * 0.55 + core * 1.6) * _Intensity;
                // The edge fades to nothing so the quad's border never shows.
                col *= saturate((1.0 - r) * 4.0);
                return half4(col * _Fade, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
