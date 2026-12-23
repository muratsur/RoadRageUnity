// Shop lettering. Unity's own font shader ignores depth, so signs drew through buildings.
Shader "RoadRage/ShopText"
{
    Properties { _MainTex ("Font Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float fog:TEXCOORD1; half4 color:COLOR; };
            V Vert(float3 vertex:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR)
            {
                V o;
                o.pos=TransformObjectToHClip(vertex);
                o.uv=uv;
                o.fog=ComputeFogFactor(o.pos.z);
                o.color=color;
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                half alpha=i.color.a*SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).a;
                return half4(MixFog(i.color.rgb,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
