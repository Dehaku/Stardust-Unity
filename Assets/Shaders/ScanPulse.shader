// The Sensor Array's scan pulse (ScanPulses): a soft additive glow. On a sphere it is brightest at the rim (a faint wash where you look
// straight through it); with _Ring on, the mesh's uv.x is the brightness (the flat ring that spreads in the ship's plane).
// The tint is per instance (_Tint: rgb colour, a strength), so every pulse of a frame is one instanced draw.
Shader "Stardust/ScanPulse"
{
    Properties
    {
        _Ring ("Ring (brightness from uv.x)", Float) = 0
        _Base ("Base brightness", Float) = 0.12
        _RimPower ("Rim power", Float) = 2.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Pulse"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Ring;
                float _Base;
                float _RimPower;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes a)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(a);
                UNITY_TRANSFER_INSTANCE_ID(a, o);
                float3 positionWS = TransformObjectToWorld(a.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(a.normalOS);
                o.viewWS = GetCameraPositionWS() - positionWS;
                o.uv = a.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Tint);
                float shape;
                if (_Ring > 0.5)
                {
                    shape = i.uv.x;
                }
                else
                {
                    float facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                    shape = lerp(_Base, 1.0, pow(saturate(1.0 - facing), _RimPower));
                }
                return half4(tint.rgb * (tint.a * shape), 0.0);
            }
            ENDHLSL
        }
    }
}
