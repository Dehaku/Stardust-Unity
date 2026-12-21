// The haze inside a gas giant's atmosphere (GasGiantView): a full-screen quad in front of the main camera, tinted the band colour and getting thicker
// with depth. Three materials share it:
// - the sky mark: at the end of the opaque queue, before the sky is drawn, pushed to the far plane with _ZTest 4 (LEqual) and no colour, it sets a
//   stencil bit on every pixel nothing opaque covers. The galaxy sky writes depth right at the far plane with a little noise, so testing against
//   depth after the sky (as this used to) passed and failed triangle by triangle on WebGL: big flickering shapes. Before the sky the depth buffer
//   holds only the exact cleared value there, so the mark is clean;
// - the sky haze: _ZTest 8 (Always), paints only the marked pixels (so the sky turns to cloud);
// - the veil: _ZTest 8 (Always), no stencil, a light overall haze over everything.
// Alpha blend, no depth writes. The mesh is a unit quad.
Shader "Stardust/GasGiantFog"
{
    Properties
    {
        _ZTest ("ZTest", Float) = 8
        _FarPlane ("Far plane (1) or near (0)", Float) = 0
        _ColorMask ("Colour mask", Float) = 15
        _StencilComp ("Stencil compare", Float) = 8
        _StencilPass ("Stencil pass", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+100" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Fog"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            ColorMask [_ColorMask]
            Stencil
            {
                Ref 128
                ReadMask 128
                WriteMask 128
                Comp [_StencilComp]
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Colour;     // rgb tint, a opacity
                float _ZTest;
                float _FarPlane;
                float _ColorMask;
                float _StencilComp;
                float _StencilPass;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                // A hair inside the far plane (exactly on it the depth test against the cleared sky is a coin toss), or at the near plane.
                #if UNITY_REVERSED_Z
                    float farZ = 1e-6;
                #else
                    float farZ = 1.0 - 1e-6;
                #endif
                float z = _FarPlane > 0.5 ? farZ : UNITY_NEAR_CLIP_VALUE;
                o.positionCS = float4(v.positionOS.x * 2.0, v.positionOS.y * 2.0, z, 1.0);
                o.uv = v.uv;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                // A touch brighter toward the top of the screen, like light falling through from above.
                float3 c = _Colour.rgb * (0.9 + 0.2 * i.uv.y);
                return float4(c, _Colour.a);
            }
            ENDHLSL
        }
    }
}
