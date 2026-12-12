Shader "FogLantern/Foliage/GrassNoCull"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        [Toggle(_ALPHABLEND_ON)] _AlphaBlend ("Alpha Blend (slower, no depth write)", Float) = 0
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "AlphaTest"
        }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On
            ZTest LEqual

            // Default blend: opaque-ish, alpha handled by clip()
            Blend One Zero

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5

            #pragma shader_feature_local _ALPHABLEND_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct FoliageInstance
            {
                float3 pos;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Cutoff;
                float _AlphaBlend;
				int _InstanceStartIndex;
            CBUFFER_END

            StructuredBuffer<FoliageInstance> all_instances;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

			Varyings vert (Attributes IN, uint instanceID : SV_InstanceID)
			{
				Varyings OUT;

				uint bufferIndex = instanceID + _InstanceStartIndex;

				FoliageInstance inst = all_instances[bufferIndex];

				float3 positionWS = IN.positionOS.xyz + inst.pos;

				OUT.positionCS = TransformWorldToHClip(positionWS);
				OUT.uv = IN.uv;

				return OUT;
			}

            half4 frag (Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half4 col = tex * _Color;

            #ifdef _ALPHABLEND_ON
                // Blended mode: queue/blend set via material; just output alpha
                return col;
            #else
                // Cutout mode: hard alpha test, writes depth normally
                clip(col.a - _Cutoff);
                return half4(col.rgb, 1.0);
            #endif
            }
            
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
