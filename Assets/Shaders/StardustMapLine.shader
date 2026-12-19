// The region map's lines (MapScreen): grids, rulers, star links, the hover cube. Vertex colour, additive, no depth; the vertex alpha is the line's opacity,
// so a line can fade along its length.
Shader "Stardust/MapLine"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "MapLine"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 positionOS : POSITION; float4 colour : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 colour : COLOR; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.colour = v.colour;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return half4(i.colour.rgb * i.colour.a, 1); }
            ENDHLSL
        }
    }
}
