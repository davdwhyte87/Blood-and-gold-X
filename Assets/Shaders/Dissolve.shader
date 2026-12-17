// Elimination dissolve: the model vanishes from the bottom up in small square "pixels",
// with a glowing cyan band at the dissolving edge. Height is in world space, so the body and
// the gun in the hands dissolve together. Simple main-light + ambient lighting (it only shows for ~1 s).
Shader "BloodAndGold/Dissolve"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [HDR] _EdgeColor ("Edge Color", Color) = (0.25, 1.8, 2.2, 1)
        _Cutoff ("Dissolve (0 whole, 1 gone)", Range(-0.2, 1.2)) = 0
        _EdgeWidth ("Edge Width", Float) = 0.07
        _MinY ("Bottom (world Y)", Float) = 0
        _MaxY ("Top (world Y)", Float) = 1.9
        _PixelSize ("Pixel Size (m)", Float) = 0.045
        _Noise ("Edge Raggedness", Range(0, 0.5)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Dissolve"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _EdgeColor;
                float _Cutoff, _EdgeWidth, _MinY, _MaxY, _PixelSize, _Noise;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            float Hash13 (float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            half4 frag (Varyings i, bool facing : SV_IsFrontFace) : SV_Target
            {
                float h = saturate((i.positionWS.y - _MinY) / max(0.001, _MaxY - _MinY));
                float3 cell = floor(i.positionWS / max(0.005, _PixelSize));
                float n = (Hash13(cell) - 0.5) * 2.0 * _Noise;
                float d = h + n - _Cutoff;          // below zero: already gone
                clip(d);

                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 N = normalize(i.normalWS) * (facing ? 1.0 : -1.0);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 lit = albedo.rgb * (SampleSH(N) + light.color * saturate(dot(N, light.direction)) * light.shadowAttenuation);

                half edge = step(d, _EdgeWidth) * step(0.0001, _Cutoff);
                return half4(lerp(lit, _EdgeColor.rgb, edge), 1);
            }
            ENDHLSL
        }
    }
}
