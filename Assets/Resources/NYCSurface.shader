Shader "RoadRage/NYCSurface"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _EmissionMap ("Interior", 2D) = "black" {}
        _RoughnessMap ("Masonry mask", 2D) = "white" {}
        _Smoothness ("Smoothness", Range(0,1)) = 0.3
        _Metallic ("Metallic", Range(0,1)) = 0
        _Kind ("Surface", Float) = 0
        _Grid ("Columns, floors, pane half width and height", Vector) = (8,8,0.34,0.34)
        _Night ("Interior lighting", Range(0,1)) = 0
        _Wetness ("Water film", Range(0,1)) = 0
        _ParkAvenue ("Mapped facade", Float) = 0
        _PhotoU ("Photo horizontal projection", Vector) = (1,0,0,0)
        _PhotoV ("Photo vertical projection", Vector) = (0,1,0,0)
        _PhotoW ("Photo perspective", Vector) = (0,0,1,0)
        _LaneWidth ("Lane width", Float) = 4.5
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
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
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
            TEXTURE2D(_RoughnessMap); SAMPLER(sampler_RoughnessMap);
            TEXTURE2D(_NYRoadReflection); SAMPLER(sampler_NYRoadReflection);
            float4x4 _NYRoadView;
            float _NYRoadReady;
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _Grid;
                float4 _PhotoU, _PhotoV, _PhotoW;
                float _Kind, _Smoothness, _Metallic, _Night, _LaneWidth, _Wetness, _ParkAvenue;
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
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 tangent : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float fog : TEXCOORD4;
                float seed : TEXCOORD5;
            };
            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.world = p.positionWS;
                o.normal = n.normalWS;
                o.tangent = float4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = v.uv;
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.seed = frac(dot(GetObjectToWorldMatrix()._m03_m23, float2(.073,.197)));
                if (_ParkAvenue > .5)
                {
                    float building = floor(v.uv.y / 64);
                    o.uv.y -= building * 64;
                    o.seed = frac(building * .618034);
                }
                return o;
            }

            float Hash(float2 p)
            {
                float3 h = frac(p.xyx * float3(.1031,.1030,.0973));
                h += dot(h,h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            // Use distance along the route, so resurfacing and tire paths continue
            // through bends and across streamed chunk boundaries.
            void Asphalt(float2 metres, inout SurfaceData s)
            {
                float2 uv = metres * .42;
                half3 stone = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                half3 broad = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,metres.yx * .067).rgb;
                float lane = metres.x / _LaneWidth;
                float wander = .22 * (Noise(float2(metres.y*.046, floor(lane))) - .5);
                float x = (frac(lane)-.5) * _LaneWidth;
                float wear = (1-smoothstep(.08,.6,abs(abs(x+wander)-.85))) * (1-smoothstep(.16,1.2,fwidth(metres.x)));
                float grain = Noise(metres * float2(.47,.12));
                float age = Hash(float2(floor(lane),floor((metres.y+Hash(float2(floor(lane),17))*64)/64)));
                float joint = abs(abs(x)-(_LaneWidth*.5-.2)+.12*(Noise(metres*1.7)-.5));
                float seam = 1-smoothstep(.012,.045+fwidth(metres.x),joint);
                float fade = 1-smoothstep(.12,.75,fwidth(metres.x));
                float tar = fade * seam * smoothstep(.28,.64,grain);
                float wet = _Wetness;
                float film = wet * smoothstep(.18,.81,grain*.65 + .35*Noise(metres*.19) + wet*.23);
                s.albedo = (stone*.78 + broad*.22) * _BaseColor.rgb *
                    (.88 + .19*age + .24*grain - .18*wear - .38*tar) * (1-.26*film);
                s.normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,uv), (.88-.3*wear)*(1-.77*film));
                s.smoothness = min(.89, _Smoothness + .10*wear + .1*tar + (grain-.5)*.13 + film*.24);
            }

            void StreetPhoto(Varyings i, inout SurfaceData s)
            {
                // Mirror at the side margins and repeat whole storeys vertically.
                // Use unwrapped derivatives to avoid blurry seams at tile edges.
                float2 uv = i.uv;
                float2 signUV = float2(1-2*step(.5,frac(uv.x*.5)),-1);
                float3 p = float3(1-abs(frac(uv.x*.5)*2-1),1-frac(uv.y),1);
                float w = dot(_PhotoW.xyz,p);
                float2 st = float2(dot(_PhotoU.xyz,p),dot(_PhotoV.xyz,p))/w;
                float2 du = (_PhotoU.xy - st.x*_PhotoW.xy)*signUV/w;
                float2 dv = (_PhotoV.xy - st.y*_PhotoW.xy)*signUV/w;
                float2 dx = ddx(uv), dy = ddy(uv);
                half3 rgb = SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,st,
                    float2(dot(du,dx),dot(dv,dx)),float2(dot(du,dy),dot(dv,dy))).rgb;
                half luma = dot(rgb,half3(.213,.715,.072));
                #ifdef UNITY_COLORSPACE_GAMMA
                    luma *= luma;
                #endif
                // Dark recesses in stone and brick, continuous glass on curtain walls.
                half pane = 1-smoothstep(.035,.16,luma);
                pane = lerp(pane,.86h,_Grid.z);
                float2 cell = uv*_Grid.xy;
                float id = Hash(floor(cell)+floor(i.seed*91));
                float2 local = frac(cell)-.5;
                float detail = 1-smoothstep(.15,.7,max(fwidth(cell.x),fwidth(cell.y)));
                half3 tint = lerp(half3(.92,.96,1.04),half3(1.05,.98,.88),i.seed);
                s.albedo = rgb*tint*_Grid.w*(1-.13*pane) + half3(.017,.029,.044)*pane;
                s.smoothness = lerp(.26,.91,pane);
                s.metallic = .12*pane;
                s.normalTS = normalize(half3((local*.036 + (float2(id,frac(id*23))-.5)*.032)*detail*pane,1));
                s.occlusion = 1-.18*pane;
                half3 lamp = lerp(half3(1,.67,.37),half3(.81,.91,1),frac(id*13));
                s.emission = lamp*_Night*pane*smoothstep(.67,.92,id)*(.24+.22*rgb);
            }

            void Facade(Varyings i, float3 viewTS, inout SurfaceData s)
            {
                float2 uv = i.uv;
                half3 base = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                half3 light = SAMPLE_TEXTURE2D(_EmissionMap,sampler_EmissionMap,uv).rgb;
                // Photogrammetry normal atlases are stored as RGB colour textures.
                if (_Kind > 3.5)
                {
                    half3 raw = SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,uv).rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                        raw = LinearToSRGB(raw);
                    #endif
                    s.normalTS = SafeNormalize(raw*2-1);
                    s.albedo = base;
                    s.smoothness = .31 + .41*saturate(light.r*4);
                    s.emission = light * (.06 + _Night*1.18);
                    return;
                }

                // Recess the interior behind the stationary frame. The eight-column
                // GIS sheets reserve their bottom quarter for retail and the plinth.
                float2 cell = uv * _Grid.xy;
                // The brick scan starts in the middle of a window on both axes.
                if (_Kind == 2 && _Grid.x == 6) cell += float2(_Grid.z > .33 ? .5 : 0,.5);
                float2 local = frac(cell)-.5;
                float2 span = _Grid.zw-abs(local);
                float edge = min(span.x,span.y);
                float aa = max(.008, fwidth(edge)*.65);
                float pane = smoothstep(-aa,aa,edge);
                float id = Hash(floor(cell)+floor(i.seed*91));
                float2 inset = local - viewTS.xy / max(.38,viewTS.z) * .095;
                float2 room = inset / _Grid.zw;
                float frame = smoothstep(.88,1.04,max(abs(room.x),abs(room.y)));
                float blind = smoothstep(.01,.04,inset.y-.27+id*.22) * step(.54,id);
                float shade = Noise(i.world.xz*.19 + i.world.y*.013);
                half3 glass = lerp(half3(.105,.155,.205),half3(.32,.40,.47),id);
                glass *= .76 + .42*saturate(room.y+.45);
                glass = lerp(glass,half3(.42,.41,.37),blind*.72);
                glass *= 1-.52*frame;
                if (_Kind < 1.5)
                {
                    pane = 1-smoothstep(.09,.74,SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,uv).r);
                    // Derive reveal normals from the actual window layout.
                    float bevel = 1-smoothstep(.0,.045+aa,abs(edge));
                    float2 n = sign(local)*bevel*.54*step(span,span.yx)*pane;
                    // Each installed pane has a slight tilt and bows at the middle.
                    // Fade the distortion before individual panes become subpixel.
                    float detail = 1-smoothstep(.18,.75,max(fwidth(cell.x),fwidth(cell.y)));
                    n += ((float2(id,frac(id*31.7))-.5)*.034 + local*.032)*pane*detail;
                    s.normalTS = normalize(float3(n,1));
                    glass = lerp(glass,base,.16+.21*_Night);
                }
                else if (_Kind < 2.5)
                {
                    s.normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,uv),1.08);
                    glass = lerp(glass,base,.28);
                    light = half3(1,.77,.51) * smoothstep(.64,.88,id);
                    if (_ParkAvenue > .5)
                    {
                        if (_Grid.x == 6)
                        {
                            half luminance = dot(base,half3(.2126,.7152,.0722));
                            half3 brick = base * half3(.98,.66,.53);
                            half3 stone = luminance * half3(1.42,1.32,1.16);
                            base = lerp(brick,stone,smoothstep(.15,.82,i.seed));
                        }
                        else glass *= lerp(half3(.76,.95,1.08),half3(1.14,1,.84),i.seed);
                        // Vary adjacent rooms in groups. Attenuate slats and reveal
                        // lines with distance to avoid flicker on receding facades.
                        float detail = 1-smoothstep(.13,.65,max(fwidth(cell.x),fwidth(cell.y)));
                        float group = Hash(floor(cell/float2(4,1)));
                        half3 tint = lerp(half3(.80,.93,1.06),half3(1.13,1.01,.88),group);
                        float reveal = smoothstep(.01,.075,edge);
                        float slats = .5+.5*cos(inset.y*94);
                        glass *= tint * (1-.16*blind*slats*detail);
                        glass *= 1-.39*(1-reveal)*detail;
                        s.normalTS = normalize(lerp(s.normalTS,half3((local*.04+
                            (float2(id,group)-.5)*.035)*detail,1),pane*.78*reveal));
                        light = lerp(half3(.75,.86,1),half3(1,.73,.44),group)
                            * smoothstep(.51,.84,group*.55+id*.45)
                            * (1-.6*frame) * (1-.35*blind);
                        // Soft dirt wash on the first few storeys, leaving glazing clear.
                        base *= lerp(.79+.17*shade,1,smoothstep(0,12,i.world.y));
                    }
                }
                else
                {
                    // Continuous storefront glass with recessed bays and a ceiling band.
                    pane = 1;
                    glass *= .72;
                    light = half3(1,.78,.55)*(.24+.64*step(.28,inset.y)+.12*id);
                }
                half3 wall = base * (.87 + .21*shade + .13*i.seed);
                s.albedo = lerp(wall,glass,pane);
                s.smoothness = lerp(.24,.84+.1*id,pane);
                s.metallic = lerp(.015,.16,pane);
                s.occlusion = 1-.28*frame*pane;
                s.emission = light * pane * (.022 + _Night*(.51+.56*id));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 t = SafeNormalize(i.tangent.xyz);
                float3x3 basis = float3x3(t,cross(n,t)*i.tangent.w,n);
                InputData d = (InputData)0;
                d.positionWS = i.world;
                d.positionCS = i.positionCS;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.world);
                SurfaceData s = (SurfaceData)0;
                s.normalTS = half3(0,0,1);
                s.alpha = s.occlusion = 1;
                if (_Kind < .5) Asphalt(i.uv,s);
                else if (_Kind > 4.5) StreetPhoto(i,s);
                else Facade(i,mul(basis,d.viewDirectionWS),s);
                d.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(s.normalTS,basis));
                d.shadowCoord = TransformWorldToShadowCoord(i.world);
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1,1,1,1);
                half4 c = UniversalFragmentPBR(d,s);
                // A polished outer layer over the rough base material. Use a broad
                // lobe on damp asphalt and a much tighter one on architectural glass.
                bool road = _Kind < .5;
                half coat = road ? _Wetness * smoothstep(.28,.8,s.smoothness)
                                 : smoothstep(.53,.86,s.smoothness);
                if (coat > .01)
                {
                    half3 coatNormal = road ? normalize(lerp(n,d.normalWS,.27)) : d.normalWS;
                    half grazing = 1-saturate(dot(coatNormal,d.viewDirectionWS));
                    half fresnel = .05h + .95h*Pow4(grazing)*grazing;
                    half3 ray = reflect(-d.viewDirectionWS,coatNormal);
                    half roughness = road ? lerp(.39,.18,coat) : .115;
                    half3 reflected = GlossyEnvironmentReflection(ray,i.world,roughness,s.occlusion,d.normalizedScreenSpaceUV);
                    if (road && _NYRoadReady > .5)
                    {
                        float4 projected = mul(_NYRoadView,float4(i.world,1));
                        float2 st = projected.xy / max(.001,projected.w)*.5+.5;
                        float edgeFade = saturate(min(min(st.x,1-st.x),min(st.y,1-st.y))*14);
                        float fade = edgeFade * (1-smoothstep(26,70,projected.w));
                        st += s.normalTS.xy * .017;
                        half3 street = SAMPLE_TEXTURE2D_LOD(_NYRoadReflection,sampler_NYRoadReflection,st,lerp(4.5,1.3,coat)).rgb;
                        reflected = lerp(reflected,street,fade);
                    }
                    half weight = coat*(road ? .06+.41*fresnel : .19+.36*fresnel);
                    c.rgb = lerp(c.rgb,reflected+s.emission,weight);
                }
                c.rgb = MixFog(c.rgb,i.fog);
                return c;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
