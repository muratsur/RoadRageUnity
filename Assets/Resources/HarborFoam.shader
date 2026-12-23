Shader "RoadRage/HarborFoam"
{
    Properties { _Night ("Night", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Night;
            CBUFFER_END
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float2 world:TEXCOORD1; float fog:TEXCOORD2; };
            V Vert(float3 v:POSITION,float2 uv:TEXCOORD0)
            {
                V o;
                float3 w=TransformObjectToWorld(v);
                o.pos=TransformWorldToHClip(w);
                o.world=w.xz;
                o.uv=uv;
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            float Hash(float2 p)
            {
                float3 a=frac(p.xyx*float3(.1031,.103,.0973));
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float Noise(float2 p)
            {
                float2 a=floor(p),t=frac(p);
                t=t*t*(3-2*t);
                return lerp(lerp(Hash(a),Hash(a+float2(1,0)),t.x),
                            lerp(Hash(a+float2(0,1)),Hash(a+1),t.x),t.y);
            }
            half4 Frag(V i):SV_Target
            {
                float x=abs(i.uv.x),age=i.uv.y;
                float foam=Noise(i.world*.55+_Time.y*.27)*.65+Noise(i.world*2.3-_Time.y*.42)*.35;
                float edge=x+.115*(foam-.5);
                float crest=1-smoothstep(.025,.155,abs(edge-.78));
                float wash=(1-smoothstep(.05,.55,edge))*(1-smoothstep(.04,.8,age));
                float wave=.5+.5*sin(65*age+9*edge+foam*4+_Time.y*1.8);
                float strength=(crest*.78+wash+.27*wave*(1-smoothstep(.55,.9,x)));
                float fade=(1-smoothstep(.15,1,age))*smoothstep(0,.04,age);
                half3 tint=lerp(half3(.72,.91,.94),half3(.13,.22,.27),_Night);
                return half4(MixFog(tint,i.fog),saturate(strength*(.25+foam)*fade));
            }
            ENDHLSL
        }
    }
}
