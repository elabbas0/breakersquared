// Heat shimmer for HDRP: hot air bends what is seen through it. Each sprite redraws the scene behind it, displaced
// by a rolling noise; the particle's alpha is how hot the air is. Nothing is tinted or darkened.
Shader "Breaker/HeatShimmer"
{
    Properties
    {
        _MainTex("Noise (RG = displacement)", 2D) = "gray" {}
        _Strength("Displacement (share of screen height)", Float) = 0.005
        _Tiling("Noise tiling", Float) = 1.6
        _Rise("Noise scroll (x, y per second)", Vector) = (0.07, -0.55, 0, 0)
        _Soft("Fade distance at surfaces (m)", Float) = 0.4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _Strength, _Tiling, _Soft;
            float4 _Rise;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float3 uvEye : TEXCOORD0;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.color = v.color;
                o.uvEye = float3(v.uv, o.positionCS.w);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                // A round patch that dies away well before the sprite's edge.
                float2 c = i.uvEye.xy * 2.0 - 1.0;
                float mask = saturate(1.0 - dot(c, c));
                mask *= mask;
                float heat = mask * i.color.a;
                float scene = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                heat *= saturate((scene - i.uvEye.z) / max(0.01, _Soft)) * saturate((i.uvEye.z - 0.3) / 1.0);

                float2 n = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uvEye.xy * _Tiling + _Rise.xy * _Time.y).rg * 2.0 - 1.0;
                float2 screen = i.positionCS.xy * _ScreenSize.zw;
                // Less displacement far away: the same air bends the view by the same angle, which is fewer pixels.
                float2 offset = n * heat * _Strength * float2(_ScreenSize.y * _ScreenSize.z, 1.0) * saturate(8.0 / max(1.0, i.uvEye.z));
                float3 behind = SampleCameraColor(saturate(screen + offset), 0);
                return float4(behind, saturate(heat * 3.0));
            }
            ENDHLSL
        }
    }
}
