Shader "Moba/Riverstone"
{
    Properties
    {
        _Blue ("Dawn", Color) = (0.20, 0.85, 1, 1)
        _Red ("Dusk", Color) = (1, 0.32, 0.22, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Blue, _Red;
            CBUFFER_END

            struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 a = floor(p), f = frac(p);
                f = f*f*(3.-2.*f);
                return lerp(lerp(Hash(a), Hash(a+float2(1,0)), f.x), lerp(Hash(a+float2(0,1)), Hash(a+1), f.x), f.y);
            }

            float Band(float d, float width)
            {
                return 1.-smoothstep(width, width + max(fwidth(d), .012), abs(d));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float2 a = abs(p);
                float2 base = float2(a.x-65., p.y);
                float r = length(base);
                float3 team = p.x < 0 ? _Blue.rgb : _Red.rgb;
                float rough = Noise(p*1.8)*.38 + Noise(p*5.3)*.15 + Noise(p*.43)*.47;
                float field = Noise(p*.19)*.7 + rough*.7;
                float3 grass = lerp(float3(.009,.045,.054), float3(.092,.238,.094), saturate(field));
                grass += float3(.06,.087,.021)*smoothstep(.61,.85,rough);
                float lane = a.y - 4.6 + .55*sin(a.x*.32) + (field-.6)*2.4;
                float edge = min(lane, r-7.2);
                float2 pos = (p + .09*(Noise(p*1.3)-.5))*float2(.66,.93);
                pos.x += .5 * (floor(pos.y) - 2.*floor(pos.y*.5));
                float2 uv = frac(pos);
                float2 bevel = min(uv,1.-uv);
                float joint = min(min(bevel.x,bevel.y), (bevel.x+bevel.y-.075)*.71);
                float3 blocks = lerp(float3(.129,.17,.163),float3(.26,.28,.213),Hash(floor(pos)));
                blocks *= .78 + .45*rough;
                blocks *= 1. + .16*Band(joint-.052,.018)*step(uv.y,.5);
                float3 path = lerp(grass*.58,blocks,smoothstep(.008,.049,joint));
                float3 col = lerp(path,grass,smoothstep(-.95,.72,edge+rough-.5));
                float speck = Noise(p*13.1);
                float moss = smoothstep(.55,.88,rough) * smoothstep(.24,.83,speck);
                col += float3(.12,.22,.045) * moss * smoothstep(-2.,0.,edge);
                float flower = smoothstep(.82,.98,speck)*smoothstep(.5,.75,field)*smoothstep(0.,2.,edge);
                col += flower * lerp(float3(.15,.19,.41),float3(.72,.45,.11),step(.48,Noise(p*.61)));
                float bridge = 1.-smoothstep(4.7,5.1,a.y);
                float river = 1.-smoothstep(3.8,4.6,a.x+rough*.7);
                float wave = Noise(p*float2(2.,6.) + float2(0.,_Time.y*.75));
                float3 water = lerp(float3(.015,.125,.18),float3(.055,.45,.39),wave*.38+a.x*.18);
                water += .21*Band(a.x-3.6+wave*.58,.025);
                col = lerp(col,water,river*(1.-bridge));
                col = lerp(col,path,bridge*(1.-smoothstep(5.3,5.6,a.x)));
                float border = Band(a.y-4.63,.065)*(1.-smoothstep(5.1,5.5,a.x));
                float angle = atan2(base.y,base.x);
                float radial = abs(frac(angle*1.90986+.5)-.5);
                float rune = Band(r-5.85,.043)+Band(r-6.42,.035)+Band(r-2.2,.047);
                rune += Band(abs(r-6.14)+radial*1.35-.25,.032);
                float inset = Band(r-6.12,.34)+Band(r-2.2,.17);
                col = lerp(col,float3(.066,.077,.07),saturate(inset+border));
                col = lerp(col,float3(.61,.404,.154),saturate(rune+border));
                col = lerp(col,team,.14*(1.-smoothstep(3.,7.,r)));
                col += team*(Band(r-6.13,.056)*step(.24,radial)+Band(r-1.86,.035)+.12*exp(-abs(r-6.1)*2.));
                float crest = abs(base.x)*.72 + abs(base.y);
                col += team*.95*(Band(crest-.9,.056)+Band(crest-.52,.025));
                float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
                col *= lerp(float3(.45,.56,.69),float3(1.,1.,1.),shadow);
                col *= 1.-.60*smoothstep(12.,22.,a.y);
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
