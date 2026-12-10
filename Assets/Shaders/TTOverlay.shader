// Unlit transparent vertex-coloured geometry: construction previews, selection markers, light beams.
// _NightScaled = 1 makes alpha follow the global night factor (headlight beams, light pools).
Shader "TT/Overlay"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _NightScaled ("Night Scaled", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        _Pulse ("Pulse", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor; float _NightScaled; float _Pulse;
            CBUFFER_END
            float _TT_Night;
            struct A { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half4 color : COLOR; };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.color = i.color * _BaseColor; return o; }
            half4 frag(V i) : SV_Target
            {
                half4 c = i.color;
                c.a *= lerp(1, _TT_Night, _NightScaled);
                c.a *= 1 - _Pulse * (0.35 + 0.35 * sin(_Time.y * 6.0));
                return c;
            }
            ENDHLSL
        }
    }
}
