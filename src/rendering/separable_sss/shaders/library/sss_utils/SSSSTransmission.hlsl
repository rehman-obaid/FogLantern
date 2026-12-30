#ifndef SSSSTRANSMISSION_INCLUDED
#define SSSSTRANSMISSION_INCLUDED

float _SSSS_NearFarBalance;
float _SSSS_ScatterScale;

float4 _SSSS_NearSigma;
float4 _SSSS_FarSigma;

float _SSSS_SubsurfaceWeight;

// ------------------------------------------------------------
// Transmission distance
// ------------------------------------------------------------

float3 GetTransmissionDistance()
{
    float balance = saturate(_SSSS_NearFarBalance);
    float scatterScale = max(_SSSS_ScatterScale, 0.0);

    float3 nearDistance = max(_SSSS_NearSigma.rgb * scatterScale, 0.0001);
    float3 farDistance = max(_SSSS_FarSigma.rgb * scatterScale, 0.0001);

    return lerp(farDistance, nearDistance, balance);
}


// ------------------------------------------------------------
// Beer-Lambert artistic transmission profile
// ------------------------------------------------------------

float3 ArtistTransmissionProfile(float thickness)
{
    float3 distanceRGB = GetTransmissionDistance();
    float opticalThickness = max(thickness, 0.0);
    return exp(-opticalThickness / distanceRGB);
}


// ------------------------------------------------------------
// Backlighting approximation
// ------------------------------------------------------------

float CalculateBacklighting(float3 normalWS, float3 lightDirectionWS)
{
    const float WRAP = 0.3;
    float NdotLBack = dot(-normalWS, lightDirectionWS);
    return saturate((NdotLBack + WRAP) / (1.0 + WRAP));
}


// ------------------------------------------------------------
// Transmission
// ------------------------------------------------------------

float3 CalculateTransmittance(Surf surfaceData, Light lightData)
{
    float3 N = normalize(surfaceData.normalWS);
    float3 L = normalize(lightData.direction);

    float backLight = CalculateBacklighting(N, L);
    float lightAttenuation = lightData.distanceAttenuation * lightData.shadowAttenuation;

    float3 profile = ArtistTransmissionProfile(surfaceData.thickness);    
    float3 transmittance = profile * lightData.color * lightAttenuation * surfaceData.baseColor.rgb * backLight;

    return transmittance * _TransmissionIntensity * _SSSS_SubsurfaceWeight;
}

#endif
