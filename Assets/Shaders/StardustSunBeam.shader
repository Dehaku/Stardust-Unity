// A neutron star's beam (SunView.Dying): an additive quad along the beam, bright down its middle and fading to its tip and its root. No texture.
Shader "Stardust/SunBeam"
{
    Properties
    {
        _Color ("Colour", Color) = (0.74, 0.88, 1, 1)
        _Strength ("Strength", Float) = 1.1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Beam"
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
                float _Strength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float along = i.uv.y;                                  // 0 at the star, 1 at the tip
                float wide = lerp(0.12, 1.0, along);                    // it opens out
                float x = (i.uv.x * 2.0 - 1.0) / wide;
                float v = exp(-x * x * 4.0) * pow(1.0 - along, 1.8) * lerp(1.6, 0.6, along) * step(abs(x) * wide, 1.0);
                return half4(_Color.rgb * v * _Strength, 1);
            }
            ENDHLSL
        }
    }
}
