Shader "RoadRage/ParkGlass"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _ParkCars[10];
            int _ParkCount;
            struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float fog:TEXCOORD2; };
            V Vert(float3 vertex:POSITION,float3 normal:NORMAL)
            {
                V o;
                o.world=TransformObjectToWorld(vertex);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(normal);
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                float3 n=normalize(i.normal), v=GetWorldSpaceNormalizeViewDir(i.world);
                float3 r=reflect(-v,n);
                half3 tint=GlossyEnvironmentReflection(r,i.world,.13,1,GetNormalizedScreenSpaceUV(i.pos));
                float opacity=.18+.46*pow(1-saturate(dot(n,v)),3);
                // Intersect the reflected view ray with simplified moving car profiles.
                // The city reflection probe supplies the stationary street behind them.
                float nearest=75;
                [loop] for (int j=0;j<_ParkCount;j++)
                {
                    float4 c=_ParkCars[j];
                    float t=(c.x-i.world.x)/(abs(r.x)<.001?.001:r.x);
                    float2 p=i.world.zy+t*r.zy-c.zy;
                    if (t<0 || t>nearest || abs(p.x)>2.2 || p.y<0 || p.y>1.55-.75*smoothstep(.95,1.95,abs(p.x))) continue;
                    nearest=t;
                    tint=lerp(half3(.08,.115,.145),half3(.53,.38,.18),c.w);
                    if(p.y>.88) tint=half3(.055,.083,.105);
                    if(abs(p.x)>1.94 && p.y>.45 && p.y<.68) tint=half3(1,.7,.42);
                    opacity=.53;
                }
                return half4(MixFog(tint*.77+half3(.028,.061,.075),i.fog),opacity);
            }
            ENDHLSL
        }
    }
}
