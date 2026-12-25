// Holds the sky (every pixel nothing solid was drawn on) at white or darker, so the glow (PictureEffects) comes from suns, engines and lamps and not from
// the nebula, whose clouds are up to ten times white. On screen nothing changes: brighter than white is cut to white there anyway. It is one triangle over
// the whole screen, just in front of the sky, drawn right after the sky; the blend keeps the darker of the two, so it reads no texture. The light the sky gives
// ships and rocks is not touched.
Shader "Stardust/SkyCap"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-499" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "SkyCap"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            BlendOp Min
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 Vert(float3 corner : POSITION) : SV_POSITION // the mesh is already in screen space
            {
                float4 far = mul(UNITY_MATRIX_P, float4(0.0, 0.0, -0.9 * _ProjectionParams.z, 1.0)); // the sky writes a depth near 0.95 of the far plane, and nothing solid is drawn beyond 0.8 (MostDrawFraction)
                return float4(corner.xy, far.z / far.w, 1.0);
            }

            half4 Frag() : SV_Target { return half4(1, 1, 1, 1); }
            ENDHLSL
        }
    }
}
