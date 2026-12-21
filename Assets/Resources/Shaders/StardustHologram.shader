// A translucent holographic sphere: glowing fresnel rim, faint scanlines, a slowly drifting latitude/longitude grid and a gentle pulse.
// Additive, no depth write, no shadows. Loaded with Resources.Load<Shader>("Shaders/StardustHologram") so builds include it.
Shader "Stardust/Hologram"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (0.2, 1, 0.45, 1)
        _Fill ("Body fill", Range(0, 0.4)) = 0.03
        _RimPower ("Rim power", Range(0.5, 8)) = 2.6
        _RimStrength ("Rim strength", Range(0, 3)) = 0.9
        _GridStrength ("Grid strength", Range(0, 1)) = 0.2
        _ScanStrength ("Scanline strength", Range(0, 1)) = 0.13
        _PulseSpeed ("Pulse speed", Float) = 1.3
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Hologram"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Fill;
                half _RimPower;
                half _RimStrength;
                half _GridStrength;
                half _ScanStrength;
                half _PulseSpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float3 dirOS : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(p.positionWS);
                o.dirOS = normalize(i.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewDirWS);
                half facing = saturate(abs(dot(n, v)));
                half rim = pow(1.0 - facing, _RimPower) * _RimStrength;

                float t = _Time.y;
                // drifting latitude/longitude grid
                float lat = asin(clamp(i.dirOS.y, -1.0, 1.0)) * 6.0 / 3.14159 ;
                float lon = atan2(i.dirOS.z, i.dirOS.x) * 12.0 / 6.28318 + t * 0.05;
                float2 g = abs(frac(float2(lat * 1.5 - t * 0.04, lon) + 0.5) - 0.5);
                half grid = smoothstep(0.06, 0.0, min(g.x, g.y) / 1.0);
                // scanlines rising slowly
                half scan = 0.5 + 0.5 * sin(i.dirOS.y * 70.0 - t * 2.5);
                scan = smoothstep(0.6, 1.0, scan);
                half pulse = 0.85 + 0.15 * sin(t * _PulseSpeed);

                half a = (_Fill + rim + grid * _GridStrength * (0.4 + rim) + scan * _ScanStrength * 0.4) * pulse;
                half3 col = _Color.rgb * (1.0 + rim * 0.6);
                return half4(col, saturate(a) * _Color.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
