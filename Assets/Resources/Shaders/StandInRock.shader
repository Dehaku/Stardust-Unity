// Far rocks: the cheap stand-ins drawn (instanced, thousands at a time) for asteroids that are not real bodies yet.
// One material serves every field: the colour comes per instance (_StandColour: rgb = the rock's average colour, worked out from what it is made
// of by StandInLook; a = how visible, 1 = solid, less = dithered out while the real body takes over). The look follows AsteroidOre.shader: URP
// main light with the same PBR, plus the space lighting globals (_BodySpaceLight, _BodyRimColour, _BodyFillDir, _BodyFillColour). No shadows and
// no additional lights, so there are few variants (WebGL).
Shader "Stardust/StandInRock"
{
    Properties
    {
        _StandColour ("Colour (rgb) and visibility (a)", Color) = (0.12, 0.1, 0.08, 1)
        _Metallic ("Metallic", Range(0, 1)) = 0.1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.25
        // Read by Lit's depth passes (UsePass below).
        [HideInInspector] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            // One batch size, the same as the streamer's InstancesPerCall. Without this the web compiles the shader again for every batch size it
            // meets (2, 32, 448, 480...), each a freeze and the big ones over a second.
            #pragma instancing_options forcemaxcount:64
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Metallic, _Smoothness;
                float _Cull;
            CBUFFER_END

            // Per instance (MaterialPropertyBlock arrays from the streamer; one value per draw for the big stand-ins).
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _StandColour)
            UNITY_INSTANCING_BUFFER_END(Props)

            // Space lighting (set globally by BodyLighting and the Graphics settings; missing = 0 = off), as AsteroidOre.shader reads them.
            float _BodySpaceLight;
            float4 _BodyRimColour;  // rgb colour, a strength
            float4 _BodyFillDir;    // xyz world direction toward the fill source, w strength
            float4 _BodyFillColour; // rgb

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float4 colour     : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                output.colour = UNITY_ACCESS_INSTANCED_PROP(Props, _StandColour);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                float3 u = f * f * (3.0 - 2.0 * f);
                float a = Hash13(i), b = Hash13(i + float3(1, 0, 0)), c = Hash13(i + float3(0, 1, 0)), d = Hash13(i + float3(1, 1, 0));
                float e = Hash13(i + float3(0, 0, 1)), g = Hash13(i + float3(1, 0, 1)), h = Hash13(i + float3(0, 1, 1)), k = Hash13(i + float3(1, 1, 1));
                return lerp(lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y), lerp(lerp(e, g, u.x), lerp(h, k, u.x), u.y), u.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Screen-door fade: the rock is dithered out while the real body takes over (visibility < 1).
                float visible = input.colour.a;
                if (visible < 0.999)
                {
                    float2 pixel = input.positionCS.xy;
                    float dither = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
                    clip(visible - dither);
                }

                // A little patchiness in object space (the mesh is unit size), like the real rock's large-scale variation.
                float patch = ValueNoise(input.positionOS * 2.7 + 11.7) * 0.6 + ValueNoise(input.positionOS * 7.3 + 41.3) * 0.4;
                half3 albedo = input.colour.rgb * max(1.0 + (patch - 0.5) * 0.7, 0.3);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = 1;
                surfaceData.alpha = 1;

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalWS;
                lighting.viewDirectionWS = viewDir;
                lighting.shadowCoord = float4(0, 0, 0, 0);
                lighting.fogCoord = input.fogFactor;
                lighting.bakedGI = SampleSH(normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(lighting, surfaceData);

                // Space lighting, the same as AsteroidOre.shader: the sky's colour rims the dark side, a nearby gas giant fills it softly.
                if (_BodySpaceLight > 0.5)
                {
                    float nv = saturate(dot(normalWS, viewDir));
                    float fres = pow(1.0 - nv, 3.0);
                    float sunFacing = saturate(dot(normalWS, _MainLightPosition.xyz) * 2.0 + 0.3);
                    color.rgb += _BodyRimColour.rgb * (_BodyRimColour.a * fres * (1.0 - sunFacing)) * (0.25 + albedo);
                    float fill = saturate(dot(normalWS, _BodyFillDir.xyz) * 0.5 + 0.5);
                    color.rgb += albedo * (1.0 - 0.6 * _Metallic) * _BodyFillColour.rgb * (_BodyFillDir.w * fill * fill);
                }

                color.rgb = MixFog(color.rgb, input.fogFactor);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        // Depth for effects that read it, as the Lit shader does for the real bodies.
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
