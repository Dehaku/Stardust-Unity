// The build mode's markers (BuildMarkers): the centre of mass (a yellow/black checkered ball) and the centre of thrust (a purple ball, arrow and line).
// Unlit, half transparent, drawn over the ship (ZTest Always) so it never vanishes inside the hull. With _Checker on, the colour alternates
// between _Color and _Color2 over 8 slices by 4 bands of the object-space direction (a unit sphere), like Kerbal Space Program's.
Shader "Stardust/BuildMarker"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.85, 0, 0.5)
        _Color2 ("Second colour", Color) = (0.05, 0.05, 0.05, 0.5)
        _Checker ("Checker (0 off, 1 on)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Marker"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Color2;
                float _Checker;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes a)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(a.positionOS.xyz);
                o.dir = a.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Checker < 0.5) return half4(_Color);
                float3 d = normalize(i.dir);
                float lon = atan2(d.z, d.x) / 6.2831853 + 0.5;       // 0..1 around
                float lat = asin(clamp(d.y, -1.0, 1.0)) / 3.1415927 + 0.5; // 0..1 pole to pole
                float cell = floor(lon * 8.0) + floor(lat * 4.0);
                return half4((fmod(cell, 2.0) < 0.5) ? _Color : _Color2);
            }
            ENDHLSL
        }
    }
}
