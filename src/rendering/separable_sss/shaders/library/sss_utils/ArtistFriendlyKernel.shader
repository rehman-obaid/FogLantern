Shader "FogLantern/SSSS_Utils/ArtistFriendlyKernel"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
	#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

    int _SSSS_StepCount;

    float _SSSS_NearFarBalance;
    float _SSSS_ScatterScale;
        
    float3 _SSSS_NearSigma;
    float3 _SSSS_FarSigma;
    
    SAMPLER(sampler_BlitTexture);

	// How much depth difference (in world units) is tolerated before we reject.
	// Exposed as a global so the artist can tune it.
	float _SSSS_DepthRejectScale; // e.g. 0.05 – 0.5 (in metres / world units)
	float _SSSS_DepthRejectPower; // e.g. 1.0 – 4.0, softness of the falloff

	float SampleLinearDepth(float2 uv)
	{
		float raw = SampleSceneDepth(uv);
		return LinearEyeDepth(raw, _ZBufferParams);
	}

	// Returns a weight in [0,1]: 1 = same surface, 0 = rejected.
	// Soft falloff instead of a hard cutoff avoids visible banding.
	float DepthRejectWeight(float2 uvCenter, float2 uvSample, float centerDepth)
	{
		float sampleDepth = SampleLinearDepth(uvSample);
		float diff = abs(sampleDepth - centerDepth);
		return diff < 0.01 ? 1.0 : 0.0;
	}

    float Gaussian1D(float r, float sigma)
    {
        const float INV_SQRT_2PI = 0.3989422804;
        return INV_SQRT_2PI / sigma * exp(-(r * r) / (2.0 * sigma * sigma));
    }
    
    float4 TestConvolve(float2 uv, float2 direction)
    {
		float4 source = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv);
		return float4(source.aaa, 1.0);
		return float4(source.a, source.a, source.a, 1.0);
	}
	    
    float4 Convolve(float2 uv, float2 direction)
    {
		float centerMask = SAMPLE_TEXTURE2D(_BlitTexture, sampler_BlitTexture, uv).a;

		// No SSS contribution at this pixel.
		if (centerMask < 0.5)
			return float4(0, 0, 0, 0);
		
		float2 texelSize = _BlitTexture_TexelSize.xy;

        float3 sum = 0.0;
        float3 totalWeight = 0.;

        float balance = saturate(_SSSS_NearFarBalance);

        float spreadMultiplier = 2; // I have added a spread multiplier for aesthetics reasons.
        float scatterRadius = max(_SSSS_ScatterScale * spreadMultiplier, 0.01);

        float3 nearSigma = max(_SSSS_NearSigma.rgb * scatterRadius, 0.01);
        float3 farSigma = max(_SSSS_FarSigma.rgb * scatterRadius, 0.01);

		float centerDepth = SampleLinearDepth(uv);
		
		[unroll(64)]
        for (int i = -_SSSS_StepCount; i <= _SSSS_StepCount; i++)
        {
            float offset = abs((float)i);

            // Move along the chosen blur axis and keep samples inside the screen.
            float2 sampleUV = clamp(uv + direction * texelSize * i, 0., 1.);
            float3 sampleColour = SAMPLE_TEXTURE2D(_BlitTexture, sampler_BlitTexture, sampleUV).rgb;

			float sampleMask = SAMPLE_TEXTURE2D(_BlitTexture, sampler_BlitTexture, sampleUV).a;
			float membershipWeight = step(0.5, sampleMask);

            // Calculate the weights w_i of u's every neighbouring pixels u_i.
            float3 w_i;
            w_i.r = balance * Gaussian1D(offset, max(nearSigma.r, 0.01)) + (1 - balance) * Gaussian1D(offset, max(farSigma.r, 0.01));
            w_i.g = balance * Gaussian1D(offset, max(nearSigma.g, 0.01)) + (1 - balance) * Gaussian1D(offset, max(farSigma.g, 0.01));
            w_i.b = balance * Gaussian1D(offset, max(nearSigma.b, 0.01)) + (1 - balance) * Gaussian1D(offset, max(farSigma.b, 0.01));

			// Depth rejection — scalar, applies to all channels.
			// w_i *= DepthRejectWeight(uv, sampleUV, centerDepth);
			// w_i *= membershipWeight;

            // Accumulate the weighted colour and track the total weight for normalisation.
            sum += sampleColour * w_i;
            totalWeight += w_i;
        }

		return float4(sum / max(totalWeight, 0.0001), centerMask);
        // return float4(sum / max(totalWeight, 0.0001), 1.0);
    }
    
    float4 HorizontalBlur(Varyings input) : SV_Target
    {
        return Convolve(input.texcoord, float2(1, 0));
    }

    float4 VerticalBlur(Varyings input) : SV_Target
    {
        return Convolve(input.texcoord, float2(0, 1));
    }
    ENDHLSL

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
        }
        ZWrite Off
        ZTest Always
        Cull Off

        // Pass 0 performs the horizontal blur
        Pass
        {
            Name "Horizontal Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment HorizontalBlur
            ENDHLSL
        }

        // Pass 1 performs the vertical blur
        Pass
        {
            Name "Vertical Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment VerticalBlur
            ENDHLSL
        }
    }
}
