Shader "TT/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.28, 0.55, 0.62, 0.75)
        _DeepColor ("Deep", Color) = (0.08, 0.25, 0.38, 0.92)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor; half4 _DeepColor;
            CBUFFER_END
            float _TT_Night;
            struct A { float4 positionOS : POSITION; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                float3 p = TransformObjectToWorld(i.positionOS.xyz);
                p.y += sin(_Time.y * 1.3 + p.x * 2.1 + p.z * 1.7) * 0.008;
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float t = _Time.y;
                float2 q = i.positionWS.xz;
                float w1 = sin(q.x * 6.0 + t * 1.6) * cos(q.y * 5.0 - t * 1.2);
                float w2 = sin((q.x + q.y) * 9.0 - t * 2.3);
                float3 n = normalize(float3(w1 * 0.05 + w2 * 0.03, 1, w2 * 0.04 - w1 * 0.025));
                float depth = i.color.a; // 0 at banks, 1 in the middle
                half4 col = lerp(_ShallowColor, _DeepColor, depth);
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float3 h = normalize(L.direction + viewDir);
                float spec = pow(saturate(dot(n, h)), 160) * 0.55 * L.shadowAttenuation;
                float fres = pow(1 - saturate(dot(n, viewDir)), 3);
                half3 amb = SampleSH(n);
                half3 c = col.rgb * (L.color * (0.55 + 0.45 * saturate(dot(n, L.direction))) * lerp(0.6, 1.0, L.shadowAttenuation) + amb) + spec * L.color + fres * amb * 0.6;
                // foam / sparkle lines near banks
                float foam = saturate(1 - depth * 3.0) * (0.5 + 0.5 * sin(q.x * 14 + q.y * 11 + t * 2.0));
                c += foam * 0.12 * (1 - _TT_Night * 0.7);
                c = MixFog(c, i.fog);
                return half4(c, saturate(col.a + fres * 0.2));
            }
            ENDHLSL
        }
    }
}
