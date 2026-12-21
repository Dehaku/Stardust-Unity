// The weather inside a gas giant's atmosphere (GasGiantView): the cloud the camera is flying through, drawn as a stack of full-screen quads at
// increasing VIEW DEPTHS, so the fog is applied by how far away the thing behind it is (no depth texture needed: the Mobile/WebGL render asset
// has none).
//
// How the layering works: a quad placed at view depth Dq with ZTest LEqual paints exactly the pixels whose opaque scene is at Dq or further.
// Layer k covers the stretch of sight line from _Layer.y to _Layer.z (view depths) and sits at depth _Layer.x (= its end), so every pixel gets the
// fog of every stretch lying wholly in front of what it shows, and a thing at depth s is fogged by roughly s. The last layer sits at half the far
// plane and reaches "to the end of the atmosphere": whatever is drawn that far out is a stand-in squeezed toward the camera (suns, planets, other
// giants, the galaxy sky: BigBodyLayout.StandInDistance), whose true distance is much bigger, so it gets all the atmosphere on its line (up to the
// exit of the atmosphere, or to the cloud tops if the line meets them). That is what hides far bodies by the amount of atmosphere between.
// The layers are drawn far to near (render queue), so they composite correctly over each other. Alpha blend, no depth writes.
//
// The fog itself: density follows GasGiantAtmosphere.Density (1 at the cloud tops, thickening fast below them, 0 at the top of the atmosphere),
// is lumped by animated noise that is stretched along the latitude bands and flows with each band's own wind (the wind bands shear against each
// other: swirling storm clouds), coloured by the band colours (smoothly blended, the storm oval tinted), lit by the star, with lightning deep
// inside (_Flash). Everything is in giant-local coordinates: _Eye is the camera's offset from the giant's centre (computed from galactic
// doubles on the C# side), so a floating-origin shift changes nothing. WebGL 2 safe: no loops over samples, two noise evaluations a pixel.
Shader "Stardust/GasGiantFog"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+100" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Fog"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BandCols[12];   // rgb colour of each band (0 = south pole), w = its flow in radians a second
                float4 _Axis;           // xyz spin axis (unit)
                float4 _SunDir;         // xyz unit direction to the nearest star
                float4 _SunColour;      // rgb light colour
                float4 _Params;         // x band count, y seed (0..1000), z unused, w the cloud tops' radius in metres
                float4 _Storm;          // xyz storm centre direction
                float4 _StormCol;       // rgb storm colour, a size
                float4 _Eye;            // xyz the camera's offset from the giant's centre (metres), w the atmosphere's top radius
                float4 _Layer;          // x view depth the quad sits at, y where its stretch of sight line starts, z where it ends (view depths)
                float4 _Flash;          // xyz direction of the lightning (unit), w its brightness (0 = none)
            CBUFFER_END

            // 1 metre of cloud-top density is this much fog: about 500 m to see through at the cloud tops.
            static const float Sigma = 1.0 / 500.0;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float2 ndc = v.positionOS.xy * 2.0;
                float D = max(_Layer.x, 0.01);
                // A point at view depth D with these screen coordinates: clip = (ndc * D, z, D). The sign of the projection's y (render
                // texture flips) is carried by P[1][1], so the ray below stays right either way.
                float zc = UNITY_MATRIX_P[2][2] * (-D) + UNITY_MATRIX_P[2][3];
                o.positionCS = float4(ndc * D, zc, D);
                float3 dirVS = float3(ndc.x / UNITY_MATRIX_P[0][0], ndc.y / UNITY_MATRIX_P[1][1], -1.0);
                o.dirWS = mul((float3x3)UNITY_MATRIX_I_V, dirVS);
                return o;
            }

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float VNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(lerp(Hash13(i), Hash13(i + float3(1, 0, 0)), f.x), lerp(Hash13(i + float3(0, 1, 0)), Hash13(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(Hash13(i + float3(0, 0, 1)), Hash13(i + float3(1, 0, 1)), f.x), lerp(Hash13(i + float3(0, 1, 1)), Hash13(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }

            // Matches GasGiantAtmosphere.Density: 1 at the cloud tops (radius Rc), exp(-altitude / 800) rescaled to 0 at 4000 m up, thick below.
            float Dens(float r, float Rc)
            {
                float alt = max(r - Rc, -4500.0);
                if (alt >= 4000.0) return 0.0;
                return max(0.0, (exp(-alt * (1.0 / 800.0)) - 0.0067379) * 1.0067837);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 P = _Eye.xyz;
                float Ra = _Eye.w;
                float Rc = _Params.w;
                float k = length(i.dirWS);
                float3 rd = i.dirWS / k;

                // Where the sight line leaves the atmosphere, or meets the cloud tops (the opaque cloud sphere is drawn there).
                float B = dot(P, rd);
                float PP = dot(P, P);
                float tEnd = -B + sqrt(max(0.0, B * B - (PP - Ra * Ra)));
                if (PP > Rc * Rc)
                {
                    float disc = B * B - (PP - Rc * Rc);
                    if (B < 0.0 && disc > 0.0) tEnd = min(tEnd, -B - sqrt(disc));
                }

                float t0 = min(_Layer.y * k, tEnd);
                float t1 = min(_Layer.z * k, tEnd);
                float L = t1 - t0;
                if (L <= 0.01) discard;

                // Optical depth of this stretch from the density at a quarter and three quarters along it.
                float3 pm = P + rd * (t0 + 0.5 * L);
                float d1 = Dens(length(P + rd * (t0 + 0.25 * L)), Rc);
                float d2 = Dens(length(P + rd * (t0 + 0.75 * L)), Rc);
                float dm = 0.5 * (d1 + d2);
                float tau = dm * L * Sigma;
                if (tau < 0.004) discard;

                float r = max(length(pm), 1.0);
                float3 nrm = pm / r;
                float s = clamp(dot(nrm, _Axis.xyz), -1.0, 1.0);
                float bands = _Params.x;
                float latT = (asin(s) * 0.31830989 + 0.5) * bands;
                int bi = (int)clamp(floor(latT), 0.0, bands - 1.0);
                float omega = _BandCols[bi].w;
                // The wind is calm at a band's edges and strongest in its middle, so neighbouring bands shear against each other.
                float prof = sqrt(max(0.0, sin(3.14159265 * frac(latT))));
                float3 adv = cross(_Axis.xyz, pm) * (omega * prof * _Time.y);

                float3 east = cross(_Axis.xyz, nrm);
                float el = length(east);
                east = el > 0.02 ? east / el : float3(1, 0, 0);
                float3 north = cross(nrm, east);
                float3 pa = pm - adv;
                // Clouds drawn out along the bands (long in the wind direction), the flow carried by the advection above.
                float3 q = float3(dot(pa, east) * (1.0 / 1100.0), dot(pa, north) * (1.0 / 450.0), dot(pa, nrm) * (1.0 / 500.0)) + _Params.y;
                float turb = VNoise(q);
                float detail = VNoise(q * 2.7 + float3(11.3, 4.1, 7.7) + turb * 1.5);
                float cloud = turb * 0.6 + detail * 0.4;

                // The storm oval: a denser, differently coloured patch.
                float sr = 0.2 * _StormCol.a;
                float storm = smoothstep(cos(sr), cos(sr * 0.5), dot(nrm, _Storm.xyz));

                // Lumpy density: clear pockets and thick banks.
                float lump = lerp(0.45, 1.6, cloud) * (1.0 + storm * 0.5);
                tau *= lump;
                float alpha = 1.0 - exp(-tau);

                // Band colour, blended smoothly between neighbours and pushed about by the turbulence.
                float tN = latT + (turb - 0.5) * 0.9 - 0.5;
                float i0 = floor(tN);
                float f = smoothstep(0.0, 1.0, tN - i0);
                int c0 = (int)clamp(i0, 0.0, bands - 1.0);
                int c1 = (int)clamp(i0 + 1.0, 0.0, bands - 1.0);
                float3 col = lerp(_BandCols[c0].rgb, _BandCols[c1].rgb, f);
                float shade = lerp(0.62, 1.22, cloud);
                col = lerp(col, _StormCol.rgb, storm * 0.6) * shade;

                float lit = saturate(dot(nrm, _SunDir.xyz) * 0.9 + 0.3);
                col *= (0.16 + 0.84 * lit) * _SunColour.rgb;
                // Deep down the cloud glows a little from within.
                col *= 1.0 + saturate(dm * 0.15) * 0.35;

                // Lightning flashing inside the thick cloud, lighting the banks in its direction.
                float bolt = _Flash.w * pow(saturate(dot(rd, _Flash.xyz) * 0.5 + 0.5), 4.0) * saturate(dm * 0.4) * (0.35 + cloud);
                col += float3(0.8, 0.88, 1.0) * bolt * 2.0;

                return float4(col, alpha);
            }
            ENDHLSL
        }
    }
}
