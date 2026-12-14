// Voxel body surface that blends up to twelve kinds of matter by how much of each the voxel holds.
// Each body has a palette (AsteroidPalette) of up to twelve slots. Voxelica's Multi Texture V2 module
// writes the slot shares (0-255) into UV3, UV4 and UV5 (slots 0-3, 4-7, 8-11). The palette tells
// this shader which slice of the matter texture array each slot uses (_SlotMatter0-2, set per renderer).
// Textures are mapped triplanar in object space so they stay put on moving, spinning asteroids.
// The texture alpha is a metal mask: where it's high, the matter's Metallic and Smoothness apply in full.
// Metallic and Smoothness per matter come from the Asteroid Ores object as global arrays.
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
            float4 _MatterSurfaces[38]; // x = metallic, y = smoothness (one per body slice: AsteroidOres.MatterSlices, MatterInfo.BodySlice)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 slotsA     : TEXCOORD2; // slot 0-3 shares (0-255)
                float4 slotsB     : TEXCOORD3; // slot 4-7 shares
                float4 slotsC     : TEXCOORD4; // slot 8-11 shares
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
                return output;
            }

            half4 Triplanar(float3 position, float3 weights, float slice)
            {
                half4 x = SAMPLE_TEXTURE2D_ARRAY(_MatterArray, sampler_MatterArray, position.zy, slice);
                half4 y = SAMPLE_TEXTURE2D_ARRAY(_MatterArray, sampler_MatterArray, position.xz, slice);
                half4 z = SAMPLE_TEXTURE2D_ARRAY(_MatterArray, sampler_MatterArray, position.xy, slice);
                return x * weights.x + y * weights.y + z * weights.z;
            }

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
                    }
                }

                // Back face = the inside of the rock seen through a gap: the same matter, dark and unlit.
                // A face wound away from the camera whose normal still faces it is a chunk-border skirt (ChunkSkirts:
                // its normal is the surface's), and it's lit like the surface around it.
                bool normalFacesViewer = dot(input.normalWS, GetWorldSpaceViewDir(input.positionWS)) > 0;
                if (!IS_FRONT_VFACE(facing, true, false) && !normalFacesViewer)
                    return half4(MixFog(albedo * _BackFaceTint.rgb, input.fogFactor), 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = 1;
                surfaceData.alpha = 1;

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalize(input.normalWS);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fogFactor;
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(lighting, surfaceData);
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
