Shader "FogLantern/Shaders/Character"
{
    Properties
    {
		[Header(Surface Data)] [Space(15)]
		_BaseColor ("Base Color", Color) = (1,1,1,1)
	
        [NoScaleOffset] _BaseMap ("Base Map", 2D) = "white" {}
        [NoScaleOffset] [Normal]_NormalMap ("Normal Map", 2D) = "bump" {}
        [NoScaleOffset] [Normal]_MicroNormalMap("Micro Normal Map", 2D) = "bump"{}
        [NoScaleOffset] _RoughnessMap("Roughness Map", 2D) = "black" {}
        [NoScaleOffset] _SpecularMap("Specular Map", 2D) = "white" {}
        [NoScaleOffset] _AOMap("Ambient Occlusion Map", 2D) = "white" {}
        [NoScaleOffset] _ThicknessMap("Thickness Map", 2D) = "white" {}
        
		[Header(Surface Data Configuration)] [Space(15)]
        _NormalStrength ("Normal Strength", Float) = 1
        _MicroNormalStrength("Micro Normal Strength", Float) = 1
        _MicroNormalScale("Micro Normal Scale", Float) = 10
        _MixNormals("Normal Mix Factor", Range(0,1)) = 0.5
	
		[Space(15)]
        _RoughnessMapStrength("Roughness Strength", Float) = 1
        _SpecularStrength("Specular Strength", Float) = 1
        _AOStrength("AO Strength", Float) = 1
        _ThicknessMultiplier("Thickness Multiplier", Float) = 1
        
		[Header(Transmission)] [Space(15)]
		_TransmissionIntensity ("Transmission Intensity", Range(0, 5)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"
        }

        Pass
        {
            // The LightMode tag matches the ShaderPassName set in UniversalRenderPipeline.cs.
            // The SRPDefaultUnlit pass and passes without the LightMode tag are also rendered by URP
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            // This multi_compile declaration is required for the Forward rendering path
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            // This multi_compile declaration is required for the Forward+ rendering path
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
				float3 normalWS   : TEXCOORD1;
				float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
            };

            struct Surf
            {
				float2 uv;
                float3 posWS;
                float3 normalWS;
                float3 viewDirectionWS;
                
                float4 baseColor;
                float alpha;
                float metallic;
                float specular;
                float roughness;
                float ao;
                float thickness;
            };

            struct FragOutput
            {
                float4 diffuseBuffer: SV_Target0;
                float4 specularBuffer: SV_Target1;
                float4 ambientBuffer: SV_Target2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                
                float _NormalStrength;
                float _MicroNormalStrength;
                float _MicroNormalScale;
                float _MixNormals;

                float _RoughnessMapStrength;
                float _SpecularStrength;
                float _AOStrength;
                float _ThicknessMultiplier;
                
                float _TransmissionIntensity;
            CBUFFER_END

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            TEXTURE2D(_MicroNormalMap);
            SAMPLER(sampler_MicroNormalMap);

            TEXTURE2D(_RoughnessMap);
            SAMPLER(sampler_RoughnessMap);

            TEXTURE2D(_SpecularMap);
            SAMPLER(sampler_SpecularMap);

            TEXTURE2D(_AOMap);
            SAMPLER(sampler_AOMap);

            TEXTURE2D(_ThicknessMap);
            SAMPLER(sampler_ThicknessMap);

            #include "library/lighting/ssss/SSSSPBR.hlsl"
            #include "library/sss_utils/SSSSTransmission.hlsl"

			Varyings vert(Attributes IN)
			{
				Varyings OUT = (Varyings)0;

				VertexPositionInputs positionInputs = GetVertexPositionInputs(IN.positionOS.xyz);
				VertexNormalInputs normalInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

				OUT.positionWS = positionInputs.positionWS;
				OUT.positionCS = positionInputs.positionCS;
				OUT.normalWS = normalInputs.normalWS;
				OUT.tangentWS = float4(normalInputs.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
				OUT.uv = IN.uv;
				return OUT;
			}

			float3x3 BuildTBN(Varyings IN)
			{
				float3 N = normalize(IN.normalWS);
				float3 T = normalize(IN.tangentWS.xyz);
				T = normalize(T - N * dot(N, T));
				float3 B = normalize(cross(N, T)) * IN.tangentWS.w;
				return float3x3(T, B, N);
			}

            half3 ProcessNormals(Varyings IN)
            {
				// TS = tangent space
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.uv));
                normalTS.xy *= _NormalStrength;
                normalTS = normalize(normalTS);

                half3 microNormalTS = UnpackNormal(SAMPLE_TEXTURE2D(_MicroNormalMap, sampler_MicroNormalMap, IN.uv * _MicroNormalScale));
                microNormalTS.xy *= _MicroNormalStrength;
                microNormalTS = normalize(microNormalTS);

                float3 mixedN = BlendNormalRNM(normalTS, microNormalTS); // For proper normal blending
                mixedN = normalize(lerp(normalTS, mixedN, _MixNormals));

				float3x3 TBN = BuildTBN(IN);

                return normalize(mul(transpose(TBN), mixedN));
            }

            // This function loops through the lights in the scene
            FragOutput LightLoop(Surf surfaceData, InputData inputData)
            {
                FragOutput lit = (FragOutput)0;

                // Main light
                float4 shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                
				FragOutput fo = PBR(surfaceData, mainLight);
				lit.diffuseBuffer += fo.diffuseBuffer;
				lit.specularBuffer += fo.specularBuffer;
                lit.diffuseBuffer.rgb += CalculateTransmittance(surfaceData, mainLight);

                #if defined(_ADDITIONAL_LIGHTS)
                #if USE_FORWARD_PLUS
                UNITY_LOOP for (uint i = 0; i < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); i++)
                {
                    Light addL = GetAdditionalLight(i, inputData.positionWS, half4(1, 1, 1, 1));
                    
                    FragOutput fo = PBR(surfaceData, addL);
					lit.diffuseBuffer += fo.diffuseBuffer;
					lit.specularBuffer += fo.specularBuffer;
					lit.diffuseBuffer.rgb += CalculateTransmittance(surfaceData, addL);
                }
                #endif

                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light addL = GetAdditionalLight(lightIndex, inputData.positionWS, half4(1, 1, 1, 1));
                    
                    FragOutput fo = PBR(surfaceData, addL);
					lit.diffuseBuffer += fo.diffuseBuffer;
					lit.specularBuffer += fo.specularBuffer;
					lit.diffuseBuffer.rgb += CalculateTransmittance(surfaceData, addL);
                LIGHT_LOOP_END
                #endif
                                
                // Ambient
				float3 ambient = surfaceData.baseColor.rgb * surfaceData.ao * SampleSH(surfaceData.normalWS);
				lit.ambientBuffer += float4(ambient, 1);

                return lit;
            }
                        
            FragOutput frag(Varyings IN)
            {                				
				// The Forward+ light loop (LIGHT_LOOP_BEGIN) requires the InputData struct to be in its scope.
                InputData inputData = (InputData)0;
                
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = ProcessNormals(IN);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                Surf surfaceData = (Surf)0;
                
				surfaceData.uv = IN.uv;
                surfaceData.posWS = inputData.positionWS;
                surfaceData.normalWS = inputData.normalWS;
                surfaceData.viewDirectionWS = inputData.viewDirectionWS;
                
                surfaceData.baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                surfaceData.baseColor *= _BaseColor; 
                
                surfaceData.roughness = SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, IN.uv).r;
                surfaceData.roughness *= _RoughnessMapStrength;
				surfaceData.roughness = saturate(surfaceData.roughness);
                
                surfaceData.specular = SAMPLE_TEXTURE2D(_SpecularMap, sampler_SpecularMap, IN.uv).r;
                surfaceData.specular *= _SpecularStrength;
				surfaceData.specular = saturate(surfaceData.specular);
                                
                surfaceData.ao = SAMPLE_TEXTURE2D(_AOMap, sampler_AOMap, IN.uv).r;
                surfaceData.ao *= _AOStrength;
				surfaceData.ao = saturate(surfaceData.ao);
                
                surfaceData.thickness = SAMPLE_TEXTURE2D(_ThicknessMap, sampler_ThicknessMap, IN.uv).r;
                surfaceData.thickness *= _ThicknessMultiplier;

				surfaceData.metallic = 0.0;
                surfaceData.alpha = surfaceData.baseColor.a;

                // Calculate Lighting
                FragOutput o = LightLoop(surfaceData, inputData);
                o.diffuseBuffer.a = 1.0;
                return o;
            }
	
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma target 2.0

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }
}
