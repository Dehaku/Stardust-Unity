// A star's surface (SunView): boiling granulation from noise of the object-space direction, so it looks the same at any size and at any
// distance from the origin (nothing here reads a world position), sunspots, limb darkening and a thin bright rim, in HDR so bloom lights it.
// No textures: three small value-noise octaves, warped, and a slow drift over time. Drawn opaque with depth writes, so nearer things hide it
// and the sky does not paint over it. The colour, seed and intensity are per star (SunView sets them through a MaterialPropertyBlock).
Shader "Stardust/Sun"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.88, 0.62, 1)
        _Intensity ("HDR intensity", Float) = 2.5
        _Seed ("Seed", Float) = 0
        _GranuleScale ("Granule scale", Float) = 6
        _Speed ("Boil speed", Float) = 0.05
        _LimbDark ("Limb darkening", Range(0, 1)) = 0.65
        _RimBoost ("Rim boost", Float) = 1.2
        _SpotAmount ("Sunspots", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Sun"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _Seed;
                float _GranuleScale;
                float _Speed;
                float _LimbDark;
                float _RimBoost;
                float _SpotAmount;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.dirOS = normalize(v.positionOS.xyz);
                o.normalWS = normalize(TransformObjectToWorldNormal(o.dirOS));
                o.viewWS = GetWorldSpaceViewDir(positionWS); // from the surface to the eye
                return o;
            }

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            float Value(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash33(i).x, n100 = Hash33(i + float3(1, 0, 0)).x;
                float n010 = Hash33(i + float3(0, 1, 0)).x, n110 = Hash33(i + float3(1, 1, 0)).x;
                float n001 = Hash33(i + float3(0, 0, 1)).x, n101 = Hash33(i + float3(1, 0, 1)).x;
                float n011 = Hash33(i + float3(0, 1, 1)).x, n111 = Hash33(i + float3(1, 1, 1)).x;
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float3 d = normalize(i.dirOS);
                float3 seedShift = float3(_Seed, _Seed * 0.73, _Seed * 1.31);

                // Convection: a slow swirl warps the sample point, and two copies of the cell pattern drift against each other, so the
                // granules swell, split and fade instead of just sliding.
                float3 q = d * _GranuleScale + seedShift;
                float3 warp = float3(Value(q * 0.5 + t * 1.3), Value(q * 0.5 + 17.0 - t), Value(q * 0.5 + 41.0 + t * 0.7)) - 0.5;
                float3 p = q + warp * 2.2;
                float a = Value(p * 2.0 + float3(0, t * 4.0, 0));
                float b = Value(p * 4.0 + float3(t * 5.0, 0, 3.0));
                float c = Value(p * 8.0 - float3(0, 0, t * 6.0));
                float cells = a * 0.5 + b * 0.32 + c * 0.18;
                // Ridged: bright cell middles with darker lanes between them.
                float lanes = smoothstep(0.25, 0.75, cells);
                float granule = lerp(0.45, 1.25, lanes);

                // A few big dark spots, drifting very slowly.
                float spots = Value(d * 2.2 + seedShift * 0.3 + t * 0.2);
                float spot = smoothstep(0.62, 0.78, spots) * _SpotAmount;
                granule *= 1.0 - 0.55 * spot;

                float mu = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float limb = 1.0 - _LimbDark * (1.0 - mu);        // centre 1, edge 1 - _LimbDark
                float rim = pow(1.0 - mu, 5.0) * _RimBoost;       // the thin bright edge
                // The edge reddens a little and the centre is a touch whiter (hotter), as a real disc does.
                float3 hot = lerp(_Color.rgb, float3(1, 1, 1), 0.25 * mu * mu);
                float3 edge = lerp(hot, _Color.rgb * float3(1.0, 0.8, 0.7), 1.0 - mu);
                // Lanes go deeper and redder than the cell middles, so the pattern reads even when bloom washes the bright parts.
                float3 deep = edge * edge * float3(1.0, 0.8, 0.6);
                float3 cellColour = lerp(deep, edge * 1.1, lanes);
                float3 colour = cellColour * (granule * limb) + _Color.rgb * rim;
                return half4(colour * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
