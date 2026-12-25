// The outline of a part a Builder drone is putting together (PartAssembler): see-through, brighter at its edges, and pushed a hair back so a piece in its
// place covers it cleanly instead of flickering with it.
Shader "Stardust/AssemblyGhost"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.35, 0.9, 1, 0.3)
        _Edge ("Edge brightness", Float) = 1.4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Ghost"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset 1, 1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Edge;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half facing = saturate(dot(normalize(i.normalWS), (half3)normalize(i.viewWS)));
                half edge = (1.0h - facing) * (1.0h - facing);
                return half4(_BaseColor.rgb * (0.35h + edge * _Edge), _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
