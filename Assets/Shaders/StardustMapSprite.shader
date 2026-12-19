// The region map's sprites (MapScreen): camera-facing quads that keep one size in PIXELS however far they are. Each vertex carries the sprite's
// centre in map space (POSITION), its corner (TEXCOORD0, -1..1), and TEXCOORD1 = (half size in pixels, shape, a shape value, glow amount).
// Shapes: 0 star (a bright core out to z of the radius, with a soft glow beyond), 1 ring, 2 filled square, 3 filled diamond, 4 hard dot (edge at z).
// Additive and without depth, so the order things are drawn in never matters. The vertex colour's alpha is the sprite's opacity.
Shader "Stardust/MapSprite"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "MapSprite"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 centre : POSITION; float4 colour : COLOR; float2 corner : TEXCOORD0; float4 shape : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; float4 shape : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float4 c = TransformObjectToHClip(v.centre);
                c.xy += v.corner * v.shape.x * 2.0 / _ScreenParams.xy * c.w;
                o.positionCS = c;
                o.colour = v.colour;
                o.uv = v.corner;
                o.shape = v.shape;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float half_px = max(i.shape.x, 1.0);
                float aa = 1.2 / half_px;
                float2 p = i.uv;
                float d = length(p);
                int shape = (int)(i.shape.y + 0.5);
                float v = 0.0;
                if (shape == 0)
                {
                    float core = i.shape.z;
                    float c = 1.0 - smoothstep(core - aa, core + aa, d);
                    float g = pow(saturate(1.0 - d), 2.4) * i.shape.w;
                    v = saturate(c + g * (1.0 - c));
                    float3 tint = lerp(i.colour.rgb, float3(1, 1, 1), c * 0.55);
                    return half4(tint * i.colour.a * v, 1);
                }
                else if (shape == 1)
                {
                    float r = 1.0 - 1.6 * aa;
                    v = 1.0 - smoothstep(aa * 0.4, aa * 1.6, abs(d - r));
                }
                else if (shape == 2)
                {
                    float m = max(abs(p.x), abs(p.y));
                    v = 1.0 - smoothstep(1.0 - 2.0 * aa, 1.0, m);
                }
                else if (shape == 3)
                {
                    float m = abs(p.x) + abs(p.y);
                    v = 1.0 - smoothstep(1.0 - 2.4 * aa, 1.0, m);
                }
                else
                {
                    float e = i.shape.z;
                    v = 1.0 - smoothstep(e - aa, e + aa, d);
                }
                return half4(i.colour.rgb * i.colour.a * v, 1);
            }
            ENDHLSL
        }
    }
}
