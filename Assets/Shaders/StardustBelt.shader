// An asteroid belt from afar (BeltView): one mesh of specks and soft clouds, laid out in metres from the star. The vertex shader puts each in front of
// the camera at the squeezed distance the far planets use (BigBodyLayout.StandInDistance), so planets hide it and it hides behind them, and fades it
// out close up, where the real asteroids are. No texture.
Shader "Stardust/Belt"
{
    Properties
    {
        _Color ("Rock", Color) = (0.8, 0.7, 0.58, 1)
        _StarColor ("Star light", Color) = (1, 0.9, 0.75, 1)
        _StarAt ("Star from the camera, metres", Vector) = (0, 0, 0, 0)
        _Squeeze ("True to, most", Vector) = (10000, 16000, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-20" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Belt"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _StarColor;
                float4 _StarAt;
                float4 _Squeeze;
            CBUFFER_END

            // kind: x its radius in metres, y 0 a speck or 1 a cloud, z its shade
            struct Attributes { float3 positionOS : POSITION; float2 corner : TEXCOORD0; float3 kind : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 corner : TEXCOORD0; float4 colour : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 to = _StarAt.xyz + v.positionOS;
                float d = max(length(to), 1.0);
                float3 way = to / d;
                float drawn = d;
                if (d > _Squeeze.x)
                {
                    float room = _Squeeze.y - _Squeeze.x, u = log(d / _Squeeze.x);
                    drawn = _Squeeze.x + room * u / (u + room / _Squeeze.x);
                }
                float cloud = v.kind.y;
                // A speck is never drawn under about a pixel: it goes fainter instead, so the far side doesn't sparkle. Nor over a few, or it shows as a disc.
                float pixel = 2.0 * d / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
                float radius = cloud > 0.5 ? v.kind.x : clamp(v.kind.x, pixel * 0.9, pixel * 2.4);
                float cover = cloud > 0.5 ? 1.0 : saturate((v.kind.x * v.kind.x) / (radius * radius) * 2.2);
                float near = cloud > 0.5 ? smoothstep(5000.0, 13000.0, d) : smoothstep(3200.0, 6500.0, d);

                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float3 at = _WorldSpaceCameraPos + (way * d + (right * v.corner.x + up * v.corner.y) * radius) * (drawn / d);
                o.positionCS = TransformWorldToHClip(at);
                o.corner = float3(v.corner, cloud);

                float facing = dot(normalize(-v.positionOS), -way);              // 1 with the star behind the camera, -1 looking toward it
                float lit = cloud > 0.5 ? 0.35 + 0.35 * facing * facing + 0.5 * pow(saturate(-facing), 6.0) : 0.25 + 0.75 * (0.5 + 0.5 * facing);
                float a = (cloud > 0.5 ? 0.13 : 0.95) * cover * near;
                o.colour = float4(_Color.rgb * _StarColor.rgb * lit * v.kind.z, 1) * a;
                if (a < 0.003) o.positionCS = float4(2, 2, 2, 1);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = dot(i.corner.xy, i.corner.xy);
                float shape = i.corner.z > 0.5 ? saturate(1.0 - r) * saturate(1.0 - r) : saturate((1.0 - r) * 3.0);
                return half4(i.colour * shape);
            }
            ENDHLSL
        }
    }
}
