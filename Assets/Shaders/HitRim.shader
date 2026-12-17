// Hit flash overlay: drawn on top of a character for ~0.1 s after a hit. A bright Fresnel rim
// plus a solid fill, additive, so the character flashes white (or any colour) and then fades back.
// _Amount (0-1) is driven per renderer with a MaterialPropertyBlock.
Shader "BloodAndGold/HitRim"
{
    Properties
    {
        [HDR] _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimPower ("Rim Power", Float) = 2.2
        _RimStrength ("Rim Strength", Float) = 1.6
        _Fill ("Solid Flash", Range(0, 1)) = 0.55
        _Amount ("Amount", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "HitRim"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half _RimPower, _RimStrength, _Fill, _Amount;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half fresnel = pow(1.0 - saturate(dot(N, V)), _RimPower);
                half3 c = _RimColor.rgb * (fresnel * _RimStrength + _Fill) * _Amount;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
