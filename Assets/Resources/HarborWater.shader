Shader "RoadRage/HarborWater"
{
    Properties { _Night ("Night", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+5" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Night;
            CBUFFER_END
            TEXTURE2D(_HarborMirror);
            SAMPLER(sampler_HarborMirror);
            float4x4 _HarborView;
            float _HarborReady;
            struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; };
            V Vert(float3 vertex:POSITION)
            {
                V o;
                o.world=TransformObjectToWorld(vertex);
                o.pos=TransformWorldToHClip(o.world);
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                float3 eye=_WorldSpaceCameraPos-i.world;
                float d=max(1,length(eye));
                float3 view=eye/d;
                float t=_Time.y;
                // World-space wave phases stay continuous across streamed sections.
                float2 p=i.world.xz;
                float2 swell=sin(float2(dot(p,float2(.47,.81)),dot(p,float2(-.63,.32)))+t*float2(1.2,-.92));
                float2 chop=sin(p*float2(2.1,3.3)+swell.yx*2+t*float2(-1.9,2.7));
                float2 slope=swell*.55+chop*.45*saturate(360/d);
                float3 n=normalize(float3(slope.x*.095,1,slope.y*.095));
                float4 clip=mul(_HarborView,float4(i.world,1));
                float2 uv=clip.xy/max(.01,clip.w)*.5+.5;
                uv+=slope*float2(.002,.014);
                float2 border=saturate(min(uv,1-uv)*28);
                half3 reflected=SAMPLE_TEXTURE2D_LOD(_HarborMirror,sampler_HarborMirror,saturate(uv),.65).rgb;
                half3 deep=lerp(half3(.027,.087,.112),half3(.004,.01,.021),_Night);
                half3 sky=lerp(half3(.19,.29,.36),half3(.026,.037,.06),_Night);
                half3 mirror=lerp(sky,reflected,border.x*border.y*_HarborReady*step(.01,clip.w));
                float fresnel=pow(1-saturate(dot(n,view)),4);
                half3 color=lerp(deep,mirror,.13+.52*fresnel);
                Light sun=GetMainLight();
                color+=sun.color*pow(saturate(dot(reflect(-view,n),sun.direction)),160)*.7;
                color+=sky*(slope.y*.065+slope.x*.05);
                return half4(lerp(color,sky,smoothstep(450,3300,d)*.55),1);
            }
            ENDHLSL
        }
    }
}
