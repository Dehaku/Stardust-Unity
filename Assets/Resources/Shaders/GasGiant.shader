// A gas giant's cloud tops (GasGiantView). Latitude bands round the spin axis (colours per band from the C# side), each band flowing at its own
// wind speed, ragged turbulent edges between bands, streaky detail, one big storm oval, limb darkening and a rim glow, lit from the nearest star
// with a dark night side. Everything is worked out from the object-space DIRECTION (the sphere is drawn unrotated, so it equals the world
// direction from the giant's centre) and time: nothing reads a world position, so a floating-origin shift changes nothing. No textures, no compute,
// no geometry shaders (WebGL safe). Opaque with depth writes like the stars. _Cull is 2 normally and 0 when the camera is inside the cloud tops.
Shader "Stardust/GasGiant"
{
    Properties
    {
        _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "GasGiant"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BandCols[12];   // rgb colour of each band (0 = south pole), w = its flow in radians a second
                float4 _Axis;           // xyz spin axis (unit)
                float4 _SunDir;         // xyz unit direction to the nearest star, w ambient light
                float4 _SunColour;      // rgb light colour
                float4 _Params;         // x band count, y seed (0..1000), z turbulence, w the radius in metres (for the close-up cloud detail)
                float4 _Haze;           // rgb rim glow colour
                float4 _Storm;          // xyz storm centre direction, w its flow in radians a second
                float4 _StormCol;       // rgb storm colour, a size (1 = about 0.22 across)
                float _Cull;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirOS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.dirOS = normalize(v.positionOS.xyz);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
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
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y), lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            float3 RotateAbout(float3 v, float3 k, float a)
            {
                float c = cos(a), s = sin(a);
                return v * c + cross(k, v) * s + k * dot(k, v) * (1.0 - c);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirOS);
                float3 axis = _Axis.xyz;
                float3 e1 = normalize(cross(axis, abs(axis.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
                float3 e2 = cross(axis, e1);
                float bandCount = _Params.x;
                float seed = _Params.y;
                float time = _Time.y;

                float s = clamp(dot(d, axis), -1.0, 1.0);
                float t0 = (asin(s) / 3.14159265 + 0.5) * bandCount;
                float fb = frac(t0);
                int b0 = (int)clamp(floor(t0), 0.0, bandCount - 1.0);
                float edge = abs(fb - 0.5) * 2.0;                       // 0 mid band, 1 on an edge
                int nb0 = (int)clamp(fb < 0.5 ? (float)b0 - 1.0 : (float)b0 + 1.0, 0.0, bandCount - 1.0);
                float wN = 0.5 * smoothstep(0.55, 1.0, edge);           // how much of the neighbour band's flow, 0.5 right on the edge

                // The pattern is carried round by each band's own wind: sample a band-local rotated direction, and blend with the
                // neighbour's near the edge so the pattern never tears.
                float3 dA = RotateAbout(d, axis, -_BandCols[b0].w * time);
                float3 dB = RotateAbout(d, axis, -_BandCols[nb0].w * time);

                // Ragged band edges: the band coordinate wobbles, more on the edges.
                float warpN = lerp(Value(dA * 3.3 + seed), Value(dB * 3.3 + seed), wN);
                // edge cubed. Keep it as exp2/log2: written as edge * edge * edge (or pow(edge, 3), which becomes that), Windows' shader
                // compiler took 17-25 s on this shader in the web build, a freeze the first time a giant came into view (now about 1.5 s).
                float warpAmp = 0.06 + 0.5 * exp2(3.0 * log2(max(edge, 0.0001)));
                float t = t0 + (warpN - 0.5) * 2.0 * warpAmp * _Params.z;
                float tb = clamp(t, 0.0, bandCount - 0.0001);
                int b = (int)floor(tb);
                float f = tb - b;
                float eb = abs(f - 0.5) * 2.0;
                int nb = (int)clamp(f < 0.5 ? (float)b - 1.0 : (float)b + 1.0, 0.0, bandCount - 1.0);
                float3 colour = lerp(_BandCols[b].rgb, _BandCols[nb].rgb, 0.5 * smoothstep(0.35, 1.0, eb));

                // Streaky detail, stretched round the planet (high frequency north to south), twisted into eddies at the edges.
                float3 pA = float3(dot(dA, e1) * 5.0, dot(dA, e2) * 5.0, s * 26.0);
                float3 pB = float3(dot(dB, e1) * 5.0, dot(dB, e2) * 5.0, s * 26.0);
                float3 twA = pA + float3(Value(pA * 0.6 + 7.0) - 0.5, Value(pA * 0.6 + 19.0) - 0.5, 0.0) * (1.0 + 5.0 * edge) * _Params.z;
                float3 twB = pB + float3(Value(pB * 0.6 + 7.0) - 0.5, Value(pB * 0.6 + 19.0) - 0.5, 0.0) * (1.0 + 5.0 * edge) * _Params.z;
                float nA = Value(twA) * 0.6 + Value(twA * 2.3 + 3.0) * 0.4;
                float nB = Value(twB) * 0.6 + Value(twB * 2.3 + 3.0) * 0.4;
                float shade = 0.80 + 0.40 * lerp(nA, nB, wN);
                colour *= shade;

                // Close-up cloud detail, in metres, carried by the band's wind: wisps stretched along the band (finer north to south),
                // swirled by a warp. Each octave fades in once it is at least a few pixels wide, so a far giant never shimmers and a
                // near one is never a flat colour.
                float radius = max(_Params.w, 1.0);
                float3 pm = lerp(dA, dB, wN) * radius;
                float3 q = pm + axis * dot(pm, axis) * 2.2;
                float metresPerPixel = max(length(fwidth(pm)), 0.01);
                float3 swirl = float3(Value(q / 2600.0 + seed), Value(q / 2600.0 + seed + 11.0), Value(q / 2600.0 + seed + 23.0)) - 0.5;
                q += swirl * 1500.0 * (0.6 + edge);
                float detail = 0.0;
                float wavelength = 1800.0, amplitude = 0.55;
                [unroll] for (int o = 0; o < 5; o++)
                {
                    float on = saturate(wavelength / metresPerPixel / 4.0 - 1.0);
                    detail += (Value(q / wavelength + seed + o * 5.3) - 0.5) * amplitude * on;
                    wavelength *= 0.4; amplitude *= 0.62;
                }
                detail *= lerp(1.0, 0.35, saturate((metresPerPixel - 4.0) / 30.0)); // from afar the bands lead, up close the wisps
                float wisp = smoothstep(0.06, 0.3, detail);    // bright cloud wisps over the band colour
                float lane = smoothstep(-0.08, -0.3, detail);  // darker lanes between them, tinted toward the neighbour band
                colour = lerp(colour, _BandCols[nb].rgb * 0.7, lane * 0.45);
                colour = colour * (1.0 + detail * 1.4) + wisp * 0.22 * (colour + 0.2);

                // The storm: one big oval that drifts with its band, with a spiral inside and a dark rim.
                float3 ds = RotateAbout(d, axis, -_Storm.w * time);
                float3 sc = normalize(_Storm.xyz);
                float3 se = normalize(cross(axis, sc));
                float3 sn = cross(sc, se);
                float size = _StormCol.a;
                float dx = dot(ds, se) / (0.24 * size), dy = dot(ds, sn) / (0.115 * size);
                float r2 = dx * dx + dy * dy;
                if (dot(ds, sc) > 0.0 && r2 < 1.6)
                {
                    float r = sqrt(r2);
                    float ang = atan2(dy, dx) + (1.0 - saturate(r)) * 4.5 + time * 0.02;
                    float arms = 0.5 + 0.5 * sin(ang * 2.0 + Value(float3(dx, dy, seed) * 2.0) * 3.0);
                    float3 stormColour = _StormCol.rgb * (0.85 + 0.3 * arms);
                    float body = smoothstep(1.0, 0.55, r);
                    float rim = smoothstep(1.25, 1.0, r) * smoothstep(0.7, 1.0, r);
                    colour = lerp(colour, stormColour, body * 0.9);
                    colour *= 1.0 - 0.35 * rim;
                }

                // Light: lit by the nearest star, dark night side with a faint ambient.
                float3 n = d;
                float3 V = normalize(i.viewWS);
                float mu = saturate(abs(dot(n, V)));
                float ndl = dot(n, _SunDir.xyz);
                float diffuse = smoothstep(-0.10, 0.55, ndl);
                float ambient = _SunDir.w;
                float3 lit = colour * (ambient * float3(0.55, 0.65, 0.9) + diffuse * _SunColour.rgb * 1.1);
                float limb = lerp(0.32, 1.0, pow(mu, 0.45));
                lit *= limb;
                float rimGlow = pow(1.0 - mu, 3.0);
                lit += _Haze.rgb * rimGlow * (0.04 + 0.7 * saturate(ndl * 0.8 + 0.35)) * 0.8;
                return float4(lit, 1.0);
            }
            ENDHLSL
        }
    }
}
