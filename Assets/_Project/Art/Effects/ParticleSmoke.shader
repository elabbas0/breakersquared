// Smoke sprites for HDRP. HDRP/Lit and HDRP/Unlit ignore a particle's own colour, so a plume drawn with them is
// every sprite at full strength in one colour: no fade, no soot, no thinning. This uses the particle's colour and
// alpha, fades where a sprite meets the ground or a truck, and takes its light from the blurred scene behind it, since a billboard has no surface to light.
Shader "Breaker/ParticleSmoke"
{
    Properties
    {
        _MainTex("Sprite (alpha = density)", 2D) = "white" {}
        _Brightness("Brightness against the surroundings", Float) = 1.5
        _Soft("Fade distance at surfaces (m)", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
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
            float _Brightness;
            float _Soft;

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
                float3 uvEye : TEXCOORD0;       // uv, eye depth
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
                float alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uvEye.xy).a * i.color.a;
                // Thin out where the sprite passes into whatever is behind it, so it never shows a cut edge.
                float scene = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                alpha *= saturate((scene - i.uvEye.z) / max(0.01, _Soft));
                // And where it is about to touch the camera.
                alpha *= saturate((i.uvEye.z - 0.15) / 0.6);
                // Lit by what is around it: the heavily blurred scene behind the sprite stands in for the light falling
                // here. Smoke can then never outshine its surroundings, whatever the hour or the exposure. (The blurred
                // scene is already exposed, so nothing more is applied.)
                float3 around = SampleCameraColor(i.positionCS.xy * _ScreenSize.zw, 6);
                float level = dot(around, float3(0.2126, 0.7152, 0.0722));
                float3 lit = lerp(float3(level, level, level), around, 0.35) * _Brightness;
                return float4(i.color.rgb * lit, alpha);
            }
            ENDHLSL
        }
    }
}
