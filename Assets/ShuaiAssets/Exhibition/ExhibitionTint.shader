// 包住头部的一层颜色：白光过渡、结束时变暗。_Spread 让颜色从 _Center 方向扩散到全屏
Shader "LazyPeople/ExhibitionTint"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Center ("Center (world)", Vector) = (0,0,0,0)
        _Spread ("Spread", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay" }
        Pass
        {
            Cull Front ZTest Always ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float4 _Center; float _Spread;
            CBUFFER_END
            struct A { float4 v : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 w : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(i.v.xyz); o.p = TransformWorldToHClip(o.w); return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 eye = GetCameraPositionWS();
                float away = acos(clamp(dot(normalize(i.w - eye), normalize(_Center.xyz - eye)), -1, 1)) / 3.14159;
                half4 c = _Color; c.a *= smoothstep(0, 0.35, _Spread * 1.35 - away);
                return c;
            }
            ENDHLSL
        }
    }
}
