Shader "RoadRage/SewerTunnel"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (0.56,0.57,0.56,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _Smoothness ("Smoothness", Range(0,1)) = 0.28
        _Metallic ("Metallic", Range(0,1)) = 0
        _WetHeight ("Wet Splash Height", Float) = 2.6
        _SootHeight ("Ceiling Soot Height", Float) = 7.5
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Smoothness;
                half _Metallic;
                float _WetHeight;
                float _SootHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 tangentWS : TEXCOORD3;
                float fogCoord : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs norm = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = norm.normalWS;
                o.tangentWS = float4(norm.tangentWS, input.tangentOS.w);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.fogCoord = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float3 p = input.positionWS;
                float3 nWS = normalize(input.normalWS);

                // Sample base concrete albedo + normal
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                half3 nTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                float3 tWS = normalize(input.tangentWS.xyz);
                float3 bWS = cross(nWS, tWS) * input.tangentWS.w;
                float3 normalWS = normalize(tWS * nTS.x + bWS * nTS.y + nWS * nTS.z);

                // World-space macro grime noise (breaks up any 4 m texture tiling)
                float2 wallCoord = float2(p.x + p.z, p.y);
                float macroGrime = ValueNoise(wallCoord * 0.14) * 0.65 + ValueNoise(wallCoord * 0.48) * 0.35;
                albedo *= lerp(0.74h, 1.12h, (half)macroGrime);

                // Poured-concrete formwork panel seams (4.5 m horizontal x 2.2 m vertical)
                float2 panel = frac(float2((p.x + p.z) * 0.222, p.y * 0.454));
                float seamH = smoothstep(0.025, 0.0, min(panel.y, 1.0 - panel.y));
                float seamV = smoothstep(0.015, 0.0, min(panel.x, 1.0 - panel.x));
                float seam = max(seamH, seamV) * (1.0 - abs(nWS.y));
                albedo *= (1.0h - (half)(seam * 0.32));

                // Vertical water seepage streaks running down the walls
                float streakCol = ValueNoise(float2((p.x + p.z) * 1.15, floor(p.y * 0.12) * 3.1));
                float streakMask = smoothstep(0.56, 0.88, streakCol) * smoothstep(_SootHeight + 1.5, 0.6, p.y) * (1.0 - abs(nWS.y) * 0.85);

                // Lower splash-zone dampness & subtle algae/mineral darkening
                float wetNoise = ValueNoise(wallCoord * 0.35) * 0.9;
                float wetMask = saturate(1.0 - (p.y - wetNoise) / max(0.5, _WetHeight));
                float damp = saturate(max(wetMask, streakMask * 0.85));

                // Darken damp concrete & add subtle mineral/moss tint at the very bottom
                half3 dampTint = lerp(half3(0.52, 0.54, 0.52), half3(0.42, 0.48, 0.41), (half)(wetMask * 0.55));
                albedo = lerp(albedo, albedo * dampTint, (half)damp);

                // Upper vault diesel exhaust soot darkening
                float sootMask = saturate((p.y - _SootHeight) / 4.2) * saturate(0.45 + 0.55 * macroGrime);
                albedo *= lerp(1.0h, 0.54h, (half)sootMask);

                // Subtle contact AO near floor/catwalk & ceiling corners
                float floorAO = smoothstep(0.0, 0.55, abs(p.y - 0.65));
                albedo *= lerp(0.76h, 1.0h, (half)floorAO);

                // Wet streaks & splash zone catch crisp specular highlights from headlights & sodium lamps
                half smoothness = lerp(_Smoothness, 0.78h, (half)damp);
                smoothness = lerp(smoothness, 0.12h, (half)sootMask);

                InputData inputData = (InputData)0;
                inputData.positionWS = p;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(p);
                inputData.shadowCoord = TransformWorldToShadowCoord(p);
                inputData.fogCoord = input.fogCoord;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = lerp(0.68h, 1.0h, (half)floorAO);
                surfaceData.alpha = 1.0h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, input.fogCoord);
                return color;
            }
            ENDHLSL
        }
    }
}
