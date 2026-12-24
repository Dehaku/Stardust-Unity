// Voxel body surface that blends up to twelve kinds of matter by how much of each the voxel holds.
// Each body has a palette (AsteroidPalette) of up to twelve slots. Voxelica's Multi Texture V2 module
// writes the slot shares (0-255) into UV3, UV4 and UV5 (slots 0-3, 4-7, 8-11). The palette tells
// this shader which slice of the matter texture array each slot uses (_SlotMatter0-2, set per renderer).
// Textures are mapped triplanar in object space so they stay put on moving, spinning asteroids.
// The texture alpha is a metal mask: where it's high, the matter's Metallic and Smoothness apply in full.
// Metallic and Smoothness per matter come from the Asteroid Ores object as global arrays.
//
// Look upgrades (each is a global 0/1 set by the Graphics settings; all 0 = the plain look, so nothing here costs anything then):
//   _BodyBumps      grain, pits and cracks in the normal (3D noise in object space, so it doesn't swim)
//   _BodyMacro      big darker/lighter patches and a second, much larger texture scale
//   _BodyCavity     darkens by the mesh's cavity value (UV channel 5, x: 0 open .. 1 deep crevice)
//   _BodySpaceLight faint rim from the sky and a soft fill from a gas giant (_BodyRimColour, _BodyFillDir, _BodyFillColour: BodyLighting)
//   _BodyGlints     sparse sparkle on metal-rich matter, faint glow on rare matter (_MatterSurfaces z = glint, w > 0 = glow)
//   _BodyIceSheen   cool fresnel sheen on ice (_MatterSurfaces w < 0 = ice)
//   _BodyFreshCuts  untouched rock is weathered crust (duller, dustier, rougher, little metal glint); rock a tool cut into is fresh (clean, bright, full
//                   metal shine and glints). The mesh's UV channel 5 y holds it, 0 crust .. 1 fresh (BodyFresh). Off = the plain look, neither crust nor fresh.
Shader "Stardust/AsteroidOre"
{
    Properties
    {
        _MatterArray ("Matter Textures (array, RGB, A = metal mask)", 2DArray) = "" {}
        _SlotMatter0 ("Slot Matter 0-3 (set by AsteroidPalette)", Vector) = (0, 2, 1, -1)
        _SlotMatter1 ("Slot Matter 4-7 (set by AsteroidPalette)", Vector) = (-1, -1, -1, -1)
        _SlotMatter2 ("Slot Matter 8-11 (set by AsteroidPalette)", Vector) = (-1, -1, -1, -1)

        [Header(Mapping)]
        _Tiling ("Texture Repeats Per Metre", Float) = 0.35
        _TriplanarSharpness ("Triplanar Blend Sharpness", Range(1, 16)) = 6
        _MaterialContrast ("Material Edge Contrast", Range(1, 8)) = 2

        [Header(Gaps)]
        _BackFaceTint ("Back Face Tint (inside of the rock)", Color) = (0.22, 0.2, 0.19, 1)
        // Read by Lit's depth and shadow passes (UsePass below). Off, so back faces are drawn there too.
        [HideInInspector] _Cull ("Cull", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            // Both sides: while a hull rebuilds, neighbouring cells can briefly disagree and leave a gap. Through it
            // you'd see the inside of the far wall; back faces draw that as dark rock instead of letting space show.
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require 2darray
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define SLOTS 12

            TEXTURE2D_ARRAY(_MatterArray); SAMPLER(sampler_MatterArray);

            CBUFFER_START(UnityPerMaterial)
                float4 _SlotMatter0, _SlotMatter1, _SlotMatter2;
                float _Tiling;
                half _TriplanarSharpness, _MaterialContrast;
                half4 _BackFaceTint;
                float _Cull;
            CBUFFER_END

            // Per-matter look, indexed by the Matter enum (set globally by AsteroidOres).
            float4 _MatterSurfaces[38]; // x = metallic, y = smoothness, z = glint strength, w = glow (> 0, rare matter) or ice sheen (< 0); one per body slice: AsteroidOres.MatterSlices, MatterInfo.BodySlice

            // Look toggles and space lighting (set globally by the Graphics settings and BodyLighting; missing = 0 = off).
            float _BodyBumps, _BodyMacro, _BodyCavity, _BodySpaceLight, _BodyGlints, _BodyIceSheen, _BodyFreshCuts;
            float4 _BodyRimColour;  // rgb colour, a strength
            float4 _BodyFillDir;    // xyz world direction toward the fill source, w strength
            float4 _BodyFillColour; // rgb
            // The home planet freezing over as its star dies (set every frame by SunRunner): its middle and reach in Unity space, and how far it has gone (0 to 1).
            float4 _BodyFrost;
            float _BodyFrostAmount;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 slotsA     : TEXCOORD2; // slot 0-3 shares (0-255)
                float4 slotsB     : TEXCOORD3; // slot 4-7 shares
                float4 slotsC     : TEXCOORD4; // slot 8-11 shares
                float2 cavity     : TEXCOORD5; // x = cavity 0 (open) .. 1 (deep crevice); y = freshness 0 (crust) .. 1 (freshly cut). Meshes without it read 0.
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
                float4 slotsA     : TEXCOORD4;
                float4 slotsB     : TEXCOORD5;
                float4 slotsC     : TEXCOORD6;
                float  fogFactor  : TEXCOORD7;
                float2 cavity     : TEXCOORD8; // x cavity, y freshness
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.slotsA = input.slotsA;
                output.slotsB = input.slotsB;
                output.slotsC = input.slotsC;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                output.cavity = input.cavity;
                return output;
            }

            // Compile time matters here: the web build stops for as long as Windows' shader compiler takes the first time a rock is drawn (about 2.4 s
            // before 2026-12-22, about 1.7 s since the noise is one loop and hashes four corners at a time). Check it before adding to this shader.
            half4 Triplanar(float3 position, float3 weights, float slice)
            {
                half4 x = SAMPLE_TEXTURE2D_ARRAY(_MatterArray, sampler_MatterArray, position.zy, slice);
                half4 y = SAMPLE_TEXTURE2D_ARRAY(_MatterArray, sampler_MatterArray, position.xz, slice);
                half4 z = SAMPLE_TEXTURE2D_ARRAY(_MatterArray, sampler_MatterArray, position.xy, slice);
                return x * weights.x + y * weights.y + z * weights.z;
            }

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            // Value noise (0-1) and its derivative with respect to x: (value, d/dx, d/dy, d/dz). Quintic fade.
            float4 Noised(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float3 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
                // The hash of the eight corners (Hash13 of i + 0 or 1 on each axis), four at a time.
                float4 cx = frac((i.x + float4(0, 1, 0, 1)) * 0.1031), cy = frac((i.y + float4(0, 0, 1, 1)) * 0.1031);
                float2 cz = frac((i.z + float2(0, 1)) * 0.1031);
                float4 flat4 = cy * (cy + 31.32);
                float4 d0 = cx * (cz.x + 31.32) + flat4 + cz.x * (cx + 31.32), d1 = cx * (cz.y + 31.32) + flat4 + cz.y * (cx + 31.32);
                float4 h0 = frac((cx + cy + 2.0 * d0) * (cz.x + d0)), h1 = frac((cx + cy + 2.0 * d1) * (cz.y + d1));
                float a = h0.x, b = h0.y, c = h0.z, d = h0.w, e = h1.x, g = h1.y, h = h1.z, k = h1.w;
                float k1 = b - a, k2 = c - a, k3 = e - a;
                float k4 = a - b - c + d, k5 = a - c - e + h, k6 = a - b - e + g;
                float k7 = -a + b + c - d + e - g - h + k;
                float v = a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z;
                float3 dv = du * float3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z,
                                        k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x,
                                        k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y);
                return float4(v, dv);
            }

            // Slope (object space gradient of a height field) of grain, pits and cracks at a point; crack = 0..1 how deep in a crack.
            float3 BumpGradient(float4 nA, float4 nB, float4 nC, float nKeep, float dist, out float crack)
            {
                float fadeA = 1.0 - saturate((dist - 40.0) / 140.0);
                float fadeB = 1.0 - saturate((dist - 10.0) / 40.0);
                float fadeC = 1.0 - saturate((dist - 60.0) / 150.0);
                float3 g = 0;
                crack = 0;
                g += nA.yzw * (0.06 * 4.0 * fadeA);
                g += nB.yzw * (0.026 * 11.0 * fadeB);
                // Cracks: where a smooth noise crosses its middle value, a groove with steep walls. The grain noise jitters the
                // line so it's jagged, and a slow noise keeps only some stretches of it, so cracks read as broken fractures
                // rather than the closed, even loops of a contour map.
                float keep = smoothstep(0.42, 0.62, nKeep);
                float s = nC.x * 2.0 - 1.0;
                float t = saturate(abs(s) / 0.035);
                float slope = 0.03 * 6.0 * t * (1.0 - t) / 0.035;
                g += (slope * sign(s) * 2.0 * 1.3 * fadeC * keep) * nC.yzw;
                crack = (1.0 - t * t * (3.0 - 2.0 * t)) * fadeC * keep;
                float len = length(g);
                if (len > 1.4) g *= 1.4 / len;
                return g;
            }

            // Where each noise is taken (x scale, y offset): grain, fine grain, cracks, which stretches of them show, three sizes of patches, the
            // ragged edge of a fresh cut, the breathing of rare matter's glow.
            static const float2 NoiseAt[9] = { float2(4.0, 7.3), float2(11.0, 19.1), float2(1.3, 3.7), float2(0.35, 29.1), float2(0.045, 11.7),
                                               float2(0.17, 41.3), float2(0.8, 77.1), float2(3.1, 5.3), float2(0.6, 0.0) };

            half4 Frag(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float matter[SLOTS] = { _SlotMatter0.x, _SlotMatter0.y, _SlotMatter0.z, _SlotMatter0.w, _SlotMatter1.x, _SlotMatter1.y, _SlotMatter1.z, _SlotMatter1.w, _SlotMatter2.x, _SlotMatter2.y, _SlotMatter2.z, _SlotMatter2.w };
                float share[SLOTS] = { input.slotsA.x, input.slotsA.y, input.slotsA.z, input.slotsA.w, input.slotsB.x, input.slotsB.y, input.slotsB.z, input.slotsB.w, input.slotsC.x, input.slotsC.y, input.slotsC.z, input.slotsC.w };

                // Shares: drop unused slots, normalise, then sharpen so borders read as veins rather than smears.
                float total = 0;
                [unroll] for (int i = 0; i < SLOTS; i++) { share[i] = matter[i] >= 0 ? max(share[i], 0) : 0; total += share[i]; }
                if (total < 1) { share[0] = 1; total = 1; }
                float sharp = 0;
                [unroll] for (int j = 0; j < SLOTS; j++) { share[j] = pow(max(share[j] / total, 0), _MaterialContrast); sharp += share[j]; }

                float3 normalOS = normalize(input.normalOS);
                float3 axis = pow(abs(normalOS), _TriplanarSharpness);
                axis /= max(axis.x + axis.y + axis.z, 1e-4);
                float3 uvw = input.positionOS * _Tiling;

                half3 albedo = 0;
                half metallic = 0, smoothness = 0;
                float glint = 0, ice = 0, domW = 0, domSlice = 0;
                float3 glow = 0;
                [unroll] for (int k = 0; k < SLOTS; k++)
                {
                    float w = share[k] / max(sharp, 1e-4);
                    [branch] if (w > 0.002)
                    {
                        float slice = max(matter[k], 0);
                        half4 tex = Triplanar(uvw + frac(slice * 0.37), axis, slice); // offset so neighbouring matter doesn't line up
                        float4 surface = _MatterSurfaces[(int)slice];
                        albedo += tex.rgb * w;
                        metallic += tex.a * surface.x * w;
                        smoothness += lerp(0.08, surface.y, tex.a) * w;
                        glint += surface.z * lerp(0.4, 1.0, tex.a) * w;
                        glow += (tex.rgb / max(max(tex.r, max(tex.g, tex.b)), 0.05)) * (max(surface.w, 0.0) * w);
                        ice += max(-surface.w, 0.0) * w;
                        if (w > domW) { domW = w; domSlice = slice; }
                    }
                }

                // Back face = the inside of the rock seen through a gap: the same matter, dark and unlit.
                // A face wound away from the camera whose normal still faces it is a chunk-border skirt (ChunkSkirts:
                // its normal is the surface's), and it's lit like the surface around it.
                bool normalFacesViewer = dot(input.normalWS, GetWorldSpaceViewDir(input.positionWS)) > 0;
                if (!IS_FRONT_VFACE(facing, true, false) && !normalFacesViewer)
                    return half4(MixFog(albedo * _BackFaceTint.rgb, input.fogFactor), 1);

                float3 positionOS = input.positionOS;
                float viewDist = distance(_WorldSpaceCameraPos, input.positionWS);
                float fresh = saturate(input.cavity.y);
                float glowAmount = max(glow.x, max(glow.y, glow.z));

                // All the noise the look needs, in one loop: only what is wanted here is worked out, and the shader holds one copy of the noise.
                bool wantBumps = _BodyBumps > 0.5 && viewDist < 220.0, wantMacro = _BodyMacro > 0.5;
                float4 noise[9];
                bool want[9] = { wantBumps, wantBumps && viewDist < 49.95, wantBumps, wantBumps, wantMacro, wantMacro, wantMacro,
                                 _BodyFreshCuts > 0.5 && fresh > 0.001 && fresh < 0.999, _BodyGlints > 0.5 && glowAmount > 0.01 };
                [loop] for (int q = 0; q < 9; q++)
                {
                    noise[q] = 0;
                    [branch] if (want[q])
                    {
                        float2 at = NoiseAt[q];
                        noise[q] = Noised(positionOS * at.x + at.y + (q == 2 ? (noise[0].x - 0.5) * 0.45 : 0.0));
                    }
                }

                // Fresh cuts: crust is a little duller, dustier and rougher than the plain look, fresh a little cleaner and brighter with the full metal
                // shine. The mesh's freshness ramps across a voxel or two at a cut's edge; a slow noise roughens that edge so it isn't a clean line.
                float freshAmt = 1.0;
                if (_BodyFreshCuts > 0.5)
                {
                    float f = fresh;
                    if (f > 0.001 && f < 0.999) f = saturate(f + (noise[7].x - 0.5) * 0.35);
                    freshAmt = smoothstep(0.1, 0.9, f);
                    half lum = Luminance(albedo);
                    half3 crustCol = lerp(half3(lum, lum, lum), albedo, 0.62) * half3(0.8, 0.76, 0.71);
                    half3 freshCol = lerp(half3(lum, lum, lum), albedo, 1.18) * 1.32;
                    albedo = lerp(crustCol, freshCol, freshAmt);
                    metallic *= lerp(0.3, 1.0, freshAmt);
                    smoothness = saturate(smoothness * lerp(0.6, 1.08, freshAmt));
                    glint *= lerp(0.12, 1.0, freshAmt);
                }

                float3 normalWS = normalize(input.normalWS);

                // Surface bumps: tilt the normal by the slope of grain, pits and cracks (object-space noise).
                float crack = 0;
                if (wantBumps)
                {
                    float3 slope = BumpGradient(noise[0], noise[1], noise[2], noise[3].x, viewDist, crack);
                    slope -= dot(slope, normalOS) * normalOS;
                    normalWS = normalize(TransformObjectToWorldNormal(normalize(normalOS - slope)));
                    albedo *= 1.0 - 0.5 * crack;
                }

                // Large-scale variation: patches of dark and light, a slight warm/cool drift, and the main matter again at a much larger scale.
                if (wantMacro)
                {
                    float m1 = noise[4].x;
                    float m2 = noise[5].x;
                    float m3 = noise[6].x;
                    float patch = (m1 - 0.5) * 0.9 + (m2 - 0.5) * 0.6 + (m3 - 0.5) * 0.4;
                    albedo *= max(1.0 + patch * 0.6, 0.3);
                    albedo *= lerp(float3(1.05, 1.0, 0.93), float3(0.93, 0.99, 1.06), saturate(m1 * 1.6 - 0.3));
                    half3 big = Triplanar(uvw * 0.17 + 0.31, axis, domSlice).rgb;
                    half3 mean = SAMPLE_TEXTURE2D_ARRAY_LOD(_MatterArray, sampler_MatterArray, float2(0.5, 0.5), domSlice, 9).rgb;
                    float ratio = Luminance(big) / max(Luminance(mean), 0.03);
                    albedo *= lerp(1.0, clamp(ratio, 0.55, 1.6), 0.7 * saturate(domW));
                }

                // Ice over the ground: from the poles down as the light goes, patchy at its edge, less in freshly cut rock.
                [branch] if (_BodyFrostAmount > 0.001 && distance(input.positionWS, _BodyFrost.xyz) < _BodyFrost.w)
                {
                    float3 up = normalize(input.positionWS - _BodyFrost.xyz);
                    float patches = wantMacro ? noise[4].x * 0.6 + noise[5].x * 0.4 : 0.5;
                    float ice01 = smoothstep(0.0, 0.25, _BodyFrostAmount * 1.5 - (1.0 - abs(up.y)) * 0.7 - patches * 0.55);
                    ice01 *= saturate(dot(normalWS, up) * 1.5 + 0.35) * (_BodyFreshCuts > 0.5 ? 1.0 - 0.8 * fresh : 1.0);
                    albedo = lerp(albedo, half3(0.62, 0.72, 0.82), 0.9 * ice01);
                    metallic *= 1.0 - ice01;
                    smoothness = lerp(smoothness, 0.55, ice01);
                    glint *= 1.0 - ice01;
                    glow *= 1.0 - ice01;
                }

                float cavity = _BodyCavity > 0.5 ? saturate(input.cavity.x) : 0.0;
                if (cavity > 0) albedo *= 1.0 - 0.4 * cavity;

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = 1.0 - 0.95 * cavity;
                surfaceData.alpha = 1;

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalWS;
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fogFactor;
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(lighting, surfaceData);

                if (cavity > 0) color.rgb *= 1.0 - 0.4 * cavity; // crevices also hide from the direct light

                float nv = saturate(dot(normalWS, lighting.viewDirectionWS));
                float fres = pow(1.0 - nv, 3.0);
                float sunFacing = saturate(dot(normalWS, _MainLightPosition.xyz) * 2.0 + 0.3);

                // Space lighting: the sky's colour rims the dark side, a nearby gas giant fills it softly.
                if (_BodySpaceLight > 0.5)
                {
                    color.rgb += _BodyRimColour.rgb * (_BodyRimColour.a * fres * (1.0 - sunFacing)) * (0.25 + albedo);
                    float fill = saturate(dot(normalWS, _BodyFillDir.xyz) * 0.5 + 0.5);
                    color.rgb += albedo * (1.0 - 0.6 * metallic) * _BodyFillColour.rgb * (_BodyFillDir.w * fill * fill);
                }

                if (_BodyGlints > 0.5)
                {
                    // Sparse pinpoints: each cell of a small 3D grid holds a tiny facet at a random spot and angle; it flashes only when
                    // the half vector between sun and eye lines up with it, so the sparkles come and go as the view moves.
                    if (glint > 0.03 && viewDist < 110.0)
                    {
                        float3 cp = positionOS * 12.0;
                        float3 cell = floor(cp);
                        float3 spotAt = Hash33(cell);
                        float present = step(0.55, Hash13(cell + 17.0));
                        float spot = smoothstep(0.35, 0.0, length(frac(cp) - spotAt)) * present;
                        if (spot > 0.0)
                        {
                            float3 facet = normalize(normalWS + (Hash33(cell + 3.1) * 2.0 - 1.0) * 0.55);
                            Light sun = GetMainLight(lighting.shadowCoord, lighting.positionWS, lighting.shadowMask);
                            float3 halfV = normalize(sun.direction + lighting.viewDirectionWS);
                            float flash = pow(saturate(dot(facet, halfV)), 48.0);
                            float distanceFade = 1.0 - saturate((viewDist - 50.0) / 60.0);
                            color.rgb += sun.color * (sun.distanceAttenuation * sun.shadowAttenuation) * (flash * spot * 6.0 * saturate(glint) * distanceFade);
                        }
                    }
                    // Rare matter: a faint, slowly breathing glow in its own colour (stays well under 1: it must not read as a light).
                    if (glowAmount > 0.01)
                    {
                        float breath = 0.85 + 0.15 * sin(_Time.y * 0.8 + noise[8].x * 6.0);
                        color.rgb += glow * (0.14 * breath);
                    }
                }

                // Ice: a cool sheen toward the edges of the shape.
                if (_BodyIceSheen > 0.5 && ice > 0.02)
                {
                    float lit = 0.35 + 0.65 * saturate(dot(normalWS, _MainLightPosition.xyz) * 0.7 + 0.4);
                    color.rgb += float3(0.45, 0.72, 1.0) * (saturate(ice) * (0.04 + 0.5 * fres) * lit);
                }

                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        // Opaque geometry: Lit's passes cast shadows and write depth/normals for SSAO without needing our properties.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
