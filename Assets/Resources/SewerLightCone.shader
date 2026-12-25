Shader "RoadRage/SewerLightCone"
{
    Properties
    {
        [MainColor] _BaseColor ("Beam Color", Color) = (0.75,0.88,0.95,0.16)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fogCoord : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.uv = input.uv;
                o.fogCoord = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Soft vertical falloff (brightest near source at v=1, fading smoothly toward v=0)
                float vFade = smoothstep(0.0, 0.75, input.uv.y) * smoothstep(1.0, 0.90, input.uv.y);
                // Soft horizontal edges so cards never show hard borders
                float hFade = sin(saturate(input.uv.x) * 3.14159265);
                hFade = hFade * hFade;
                half alpha = _BaseColor.a * (half)(vFade * hFade);
                half3 col = _BaseColor.rgb * alpha;
                // Fade out gracefully in deep fog
                col = MixFogColor(col, half3(0, 0, 0), input.fogCoord);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
