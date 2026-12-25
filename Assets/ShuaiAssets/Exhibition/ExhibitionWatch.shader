// 立体手表：颜色写在顶点里，自带柔和明暗和高光，不依赖场景灯光
Shader "LazyPeople/ExhibitionWatch"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Shade ("Shade", Range(0,1)) = 1
        _Gloss ("Gloss", Range(0,1)) = 0.35
        _Grow ("Grow", Range(0,1)) = 1 // 橄榄枝长出来的进度；表身没有生长数据，保持 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST; half _Shade; half _Gloss; float _Grow;
            CBUFFER_END
            struct A { float4 v : POSITION; float3 n : NORMAL; half4 c : COLOR; float2 uv : TEXCOORD0; float2 pivot : TEXCOORD1; float2 order : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; half3 c : COLOR; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 view : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // 每个顶点记着自己从哪一点长出来、排在第几，按顺序放大，末尾略微弹一下
                float3 from = float3(-i.pivot.x, i.order.x, -i.pivot.y);
                float g = saturate((_Grow * 1.35 - i.order.y) / 0.35) - 1;
                float size = _Grow >= 1 ? 1 : 1 + g * g * (2.2 * g + 1.2);
                float3 w = TransformObjectToWorld(from + (i.v.xyz - from) * size);
                o.p = TransformWorldToHClip(w); o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.c = SRGBToLinear(i.c.rgb); o.n = TransformObjectToWorldNormal(i.n); o.view = GetWorldSpaceViewDir(w);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.n), v = normalize(i.view), l = normalize(half3(0.35, 0.85, -0.4));
                half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * i.c;
                half d = dot(n, l) * 0.5 + 0.5;
                c *= lerp(1, 0.42 + 0.68 * d, _Shade);
                half s = saturate(dot(n, normalize(l + v)));
                s *= s; s *= s; s *= s; s *= s; s *= s; // 32 次方
                return half4(c + s * _Gloss, 1);
            }
            ENDHLSL
        }
    }
}
