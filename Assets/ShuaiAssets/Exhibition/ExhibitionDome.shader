// 开始房间的彩色圆罩：从内侧看，柔和的渐变色慢慢流动
Shader "LazyPeople/ExhibitionDome"
{
    Properties
    {
        _Speed ("Colour cycle speed", Float) = 0.03
        _Saturation ("Saturation", Range(0,1)) = 0.6
        _Flow ("Flow speed", Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+400" }
        Pass
        {
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Speed; float _Saturation; float _Flow;
            CBUFFER_END
            struct A { float4 v : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 d : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.p = TransformObjectToHClip(i.v.xyz); o.d = i.v.xyz; return o;
            }
            half3 Hue(float h) { return saturate(abs(frac(h + float3(0, 2.0/3, 1.0/3)) * 6 - 3) - 1); }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.d); float t = _Time.y * _Flow;
                float w = sin(d.x * 3 + t + sin(d.y * 4 - t * 0.7)) + sin(d.z * 3.4 - t * 0.8 + sin(d.x * 2.6 + t * 0.5));
                half3 c = lerp(half3(1,1,1), Hue(_Time.y * _Speed + w * 0.11 + d.y * 0.12), _Saturation);
                c = pow(c, 0.75); // 提亮，避免中间色发灰
                half ribbon = pow(saturate(1 - abs(sin(w * 1.6 + d.y * 3 + t * 0.6))), 5); // 流光
                c = saturate(c * (0.93 + 0.07 * d.y) + ribbon * 0.22);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
