// A thin glowing shell: a Shield generator's bubble (ShipFlare) and the shell the sun throws off as it collapses (SunView.Dying). Additive, brightest at
// its edge, with slow ripples in object space so it never swims when the origin moves. Seen from inside too.
Shader "Stardust/ShieldBubble"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.75, 1, 1)
        _Strength ("Strength", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Bubble"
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

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirOS : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewWS : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.dirOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.positionOS.xyz);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirOS);
                float facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float edge = pow(1.0 - facing, 3.0);
                float t = _Time.y;
                float ripple = sin(d.x * 9.0 + sin(d.y * 7.0 + t * 0.9) * 1.7 + t) * sin(d.z * 11.0 + sin(d.x * 6.0 - t * 0.7) * 1.5 - t * 1.3);
                float v = 0.03 + edge * 0.9 + saturate(ripple * 1.4 - 0.7) * 0.3;
                return half4(_Color.rgb * v * _Strength, 1);
            }
            ENDHLSL
        }
    }
}
