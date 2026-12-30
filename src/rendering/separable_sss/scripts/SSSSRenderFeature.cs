using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ForLantern.SSSS {
public enum SSSSMaterialPreset
{
    Custom,
    Skin
}

[Serializable]
public struct SSSSPresetData
{
    public SSSSMaterialPreset preset;

    [Range(0.0f, 1.0f)]
    public float nearFarBalance;
    
    public float scatterScale;

    [Range(0.0f, 1.0f)]
    public float subsurfaceWeight;

    public Vector3 nearSigma;
    public Vector3 farSigma;
}

[Serializable]
public class SSSSSettings
{
    [Header("Preset")]
    public SSSSMaterialPreset materialPreset = SSSSMaterialPreset.Custom;

    [Header("Scattering")]
    [Range(0.0f, 1.0f)] public float nearFarBalance = 0.5f;
    [Range(0.0f, 10.0f)] public float scatterScale = 2.0f;
    [Range(0.0f, 1.0f)] public float subsurfaceWeight = 1f;
    
    [Range(0.0f, 1.0f)] public float depthRejectScale = 1.0f;
    [Range(0.0f, 1.0f)] public float depthRejectPower = 1.0f;

    public Vector3 nearSigma = new Vector3(10.0f, 5.0f, 2.0f);
    public Vector3 farSigma  = new Vector3(30.0f, 15.0f, 10.0f);

    [Range(1, 128)]
    public int sampleCount = 32;

    public LayerMask ssssLayerMask;
}

public class SSSSRenderFeature : ScriptableRendererFeature
{
    [SerializeField] private Material ssssMaterial;
    [SerializeField] private Material compositeMaterial;
    [SerializeField] private SSSSSettings settings = new SSSSSettings();

    private static readonly int SSSSGlobalEnabled = Shader.PropertyToID("_SSSS_GlobalEnabled");

    [SerializeField, HideInInspector] private SSSSMaterialPreset previousPreset = SSSSMaterialPreset.Custom;
    [SerializeField, HideInInspector] private float cachedSubsurfaceWeight;
    [SerializeField, HideInInspector] private float cachedNearFarBalance;
    [SerializeField, HideInInspector] private Vector4 cachedNearSigma;
    [SerializeField, HideInInspector] private Vector4 cachedFarSigma;
    [SerializeField, HideInInspector] private float cachedScatterScale;
    [SerializeField, HideInInspector] private float cachedDepthRejectScale;
    [SerializeField, HideInInspector] private float cachedDepthRejectPower;

    private SSSSRenderPass renderPass;

    private static readonly SSSSPresetData[] presets =
    {
        new SSSSPresetData
        {
            preset = SSSSMaterialPreset.Skin,
            nearFarBalance = 0.25f,
            scatterScale = 10.0f,
            subsurfaceWeight = 1.0f,
            nearSigma = new Vector3(0.35f, 0.07f, 0.035f),
            farSigma = new Vector3(1.00f, 0.12f, 0.10f)
        },
    };

    public override void Create()
    {
        EnsureRenderPass();
        Shader.SetGlobalFloat(SSSSGlobalEnabled, isActive ? 1.0f : 0.0f);
    }

    private void OnEnable()
    {
        // Initialize cache so the first OnValidate doesn't falsely detect a user edit.
        if (settings != null)
            CacheCurrentSettings();
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(SSSSGlobalEnabled, 0.0f);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Shader.SetGlobalFloat(SSSSGlobalEnabled, isActive ? 1.0f : 0.0f);

        if (!isActive)
            return;

        if (ssssMaterial == null)
        {
            Debug.LogError("SSSSRenderFeature: SSSS material is null.");
            return;
        }

        if (compositeMaterial == null)
        {
            Debug.LogError("SSSSRenderFeature: Composite material is null.");
            return;
        }

        EnsureRenderPass();
        renderPass.SetMaterials(ssssMaterial, compositeMaterial);
        renderPass.SetSettings(settings);

        renderer.EnqueuePass(renderPass);
    }

    private void EnsureRenderPass()
    {
        if (renderPass != null)
            return;

        renderPass = new SSSSRenderPass(ssssMaterial, compositeMaterial, settings)
        {
            renderPassEvent = RenderPassEvent.AfterRenderingOpaques
        };
    }

    private void OnValidate()
    {
        if (settings == null)
            return;

        // Clamp fields that have no [Range] attribute.
        if (settings.sampleCount < 1) settings.sampleCount = 1;
        if (settings.sampleCount > 128) settings.sampleCount = 128;

        // Preset switch.
        if (settings.materialPreset != previousPreset)
        {
            ApplyMaterialPreset(settings.materialPreset);
            CacheCurrentSettings();
            previousPreset = settings.materialPreset;
            return;
        }

        // Manual edit while a preset is active -> switch to Custom.
        if (settings.materialPreset != SSSSMaterialPreset.Custom && SettingsChangedFromCache())
        {
            settings.materialPreset = SSSSMaterialPreset.Custom;
            previousPreset = SSSSMaterialPreset.Custom;
            CacheCurrentSettings();
        }
    }

    private void ApplyMaterialPreset(SSSSMaterialPreset preset)
    {
        if (preset == SSSSMaterialPreset.Custom)
            return;

        for (int i = 0; i < presets.Length; i++)
        {
            if (presets[i].preset == preset)
            {
                ApplyPreset(presets[i]);
                return;
            }
        }

        Debug.LogWarning($"SSSS preset '{preset}' has no preset data assigned.");
    }

    private void ApplyPreset(SSSSPresetData preset)
    {
        settings.nearFarBalance = preset.nearFarBalance;
        settings.nearSigma = preset.nearSigma;
        settings.farSigma = preset.farSigma;
        settings.scatterScale = preset.scatterScale;

        CacheCurrentSettings();
    }

    [ContextMenu("Reapply Current Preset")]
    private void ReapplyCurrentPreset()
    {
        if (settings == null || settings.materialPreset == SSSSMaterialPreset.Custom)
            return;

        ApplyMaterialPreset(settings.materialPreset);
        CacheCurrentSettings();
        previousPreset = settings.materialPreset;
    }

    private void CacheCurrentSettings()
    {
        cachedSubsurfaceWeight = settings.subsurfaceWeight;
        cachedNearFarBalance = settings.nearFarBalance;
        cachedNearSigma = settings.nearSigma;
        cachedFarSigma = settings.farSigma;
        cachedScatterScale = settings.scatterScale;
    }

    private bool SettingsChangedFromCache()
    {
        return
            !Mathf.Approximately(settings.subsurfaceWeight, cachedSubsurfaceWeight) ||
            !Mathf.Approximately(settings.nearFarBalance, cachedNearFarBalance) ||
            !Approximately(settings.nearSigma, cachedNearSigma) ||
            !Approximately(settings.farSigma, cachedFarSigma) ||
            !Mathf.Approximately(settings.scatterScale, cachedScatterScale);
    }

    private static bool Approximately(Vector4 a, Vector4 b)
    {
        return
            Mathf.Approximately(a.x, b.x) &&
            Mathf.Approximately(a.y, b.y) &&
            Mathf.Approximately(a.z, b.z) &&
            Mathf.Approximately(a.w, b.w);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && renderPass != null)
        {
            renderPass.Dispose();
            renderPass = null;
        }
    }
}}
