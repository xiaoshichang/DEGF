Shader "Moba/Cue Facets"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 color : COLOR;
            };

            Varyings Vert(float3 position : POSITION, half4 color : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.color = color.rgb;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 每个三角面独立受光。双面薄片的法线朝向镜头，旋转时背面仍有明暗。
                float3 n = SafeNormalize(cross(ddy(input.world), ddx(input.world)));
                n = faceforward(n, input.world - GetCameraPositionWS(), n);
                half light = saturate(dot(n, GetMainLight().direction));
                return half4(input.color * lerp(half3(.52h, .57h, .66h), 1.1h, light), 1);
            }
            ENDHLSL
        }
    }
}
