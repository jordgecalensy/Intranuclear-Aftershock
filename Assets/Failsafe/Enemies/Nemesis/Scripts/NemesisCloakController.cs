using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Controls Nemesis optical camouflage visibility (0 = solid armor, 1 = fully invisible),
    /// EMP interference disable window, and optional chest xenon flash light intensity.
    /// Automatically swaps to a translucent HDRP/Lit optical cloak material during fade transitions
    /// (with cyan hexagonal phase shimmer and smooth alpha dissolve) and restores native opaque materials
    /// when fully visible or EMP-disrupted.
    /// </summary>
    public sealed class NemesisCloakController : MonoBehaviour
    {
        private static readonly int CloakAmountProp = Shader.PropertyToID("_CloakAmount");
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorProp = Shader.PropertyToID("_Color");
        private static readonly int EmissiveColorProp = Shader.PropertyToID("_EmissiveColor");
        private static readonly int EmissiveColorLdrProp = Shader.PropertyToID("_EmissiveColorLDR");

        [SerializeField] private Renderer[] _renderers;
        [SerializeField] private Light _chestFlashLight;
        [SerializeField] private Material _stealthCloakMaterial;
        [SerializeField] private Color _cloakTint = new Color(0.55f, 0.85f, 1f, 1f);
        [SerializeField] private Color _cloakEdgeEmission = new Color(0.18f, 0.78f, 1f, 1f);
        [SerializeField] private float _cloakEmissionStrength = 14f;
        [SerializeField] private float _maxChargeLightIntensity = 1200f;
        [SerializeField] private float _flashPeakLightIntensity = 12000f;
        [SerializeField] private float _hideRenderersThreshold = 0.96f;

        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();
        private readonly Dictionary<Renderer, Material[]> _cloakMaterialArrays = new Dictionary<Renderer, Material[]>();
        private Material _runtimeCloakMat;
        private MaterialPropertyBlock _mpb;

        private float _cloakAmount;
        private float _targetCloakAmount;
        private float _cloakTransitionSpeed = 2f;
        private float _empRemainingSeconds;
        private bool _usingCloakMaterials;

        public float CloakAmount => _cloakAmount;
        public bool IsFullyCloaked => _cloakAmount >= _hideRenderersThreshold;
        public bool IsCloakSuppressedByEmp => _empRemainingSeconds > 0f;
        public float EmpRemainingSeconds => _empRemainingSeconds;

        private void Awake()
        {
            if (_renderers == null || _renderers.Length == 0)
                _renderers = GetComponentsInChildren<Renderer>(true);

            _mpb = new MaterialPropertyBlock();
            CacheOriginalMaterials();

            if (_chestFlashLight != null)
                _chestFlashLight.enabled = false;
        }

        private void OnDestroy()
        {
            RestoreOriginalMaterials();
            if (_runtimeCloakMat != null)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeCloakMat);
                else
                    DestroyImmediate(_runtimeCloakMat);
                _runtimeCloakMat = null;
            }
        }

        public void SetCloakImmediate(float amount)
        {
            _cloakAmount = Mathf.Clamp01(amount);
            _targetCloakAmount = _cloakAmount;
            ApplyVisuals();
        }

        public void FadeCloakTo(float targetAmount, float duration)
        {
            _targetCloakAmount = IsCloakSuppressedByEmp ? 0f : Mathf.Clamp01(targetAmount);
            _cloakTransitionSpeed = duration > 0.001f ? 1f / duration : 100f;
        }

        public void SuppressCloakByEmp(float duration)
        {
            _empRemainingSeconds = Mathf.Max(_empRemainingSeconds, Mathf.Max(0.1f, duration));
            _targetCloakAmount = 0f;
            _cloakAmount = 0f;
            SetFlashLightCharge(0f);
            ApplyVisuals();
        }

        public void SetFlashLightCharge(float normalizedCharge)
        {
            if (_chestFlashLight == null)
                return;

            float clamped = Mathf.Clamp01(normalizedCharge);
            _chestFlashLight.enabled = clamped > 0.01f;
            _chestFlashLight.intensity = clamped * _maxChargeLightIntensity;
        }

        public void PulseFlashPeak()
        {
            if (_chestFlashLight == null)
                return;

            _chestFlashLight.enabled = true;
            _chestFlashLight.intensity = _flashPeakLightIntensity;
        }

        public void ResetVisuals()
        {
            _empRemainingSeconds = 0f;
            SetFlashLightCharge(0f);
            SetCloakImmediate(0f);
        }

        public void Tick(float deltaTime)
        {
            if (_empRemainingSeconds > 0f)
                _empRemainingSeconds = Mathf.Max(0f, _empRemainingSeconds - Mathf.Max(0f, deltaTime));

            if (IsCloakSuppressedByEmp)
                _targetCloakAmount = 0f;

            if (!Mathf.Approximately(_cloakAmount, _targetCloakAmount))
            {
                _cloakAmount = Mathf.MoveTowards(_cloakAmount, _targetCloakAmount, _cloakTransitionSpeed * deltaTime);
                ApplyVisuals();
            }
        }

        private void ApplyVisuals()
        {
            if (_renderers == null || _renderers.Length == 0)
                return;

            if (_originalMaterials.Count == 0)
                CacheOriginalMaterials();

            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            bool hideCompletely = _cloakAmount >= _hideRenderersThreshold;
            bool inCloakTransition = !hideCompletely && _cloakAmount > 0.02f;

            if (inCloakTransition)
            {
                EnsureRuntimeCloakMaterial();
                UpdateRuntimeCloakMaterial(_cloakAmount);
                if (!_usingCloakMaterials)
                    ApplyCloakMaterials();
            }
            else if (_usingCloakMaterials)
            {
                RestoreOriginalMaterials();
            }

            ShadowCastingMode shadowMode = _cloakAmount > 0.35f
                ? ShadowCastingMode.Off
                : ShadowCastingMode.On;

            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null)
                    continue;

                r.enabled = !hideCompletely;
                r.shadowCastingMode = shadowMode;

                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(CloakAmountProp, _cloakAmount);
                r.SetPropertyBlock(_mpb);
            }
        }

        private void CacheOriginalMaterials()
        {
            _originalMaterials.Clear();
            _cloakMaterialArrays.Clear();
            if (_renderers == null)
                return;

            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r != null)
                    _originalMaterials[r] = r.sharedMaterials;
            }
        }

        private void EnsureRuntimeCloakMaterial()
        {
            if (_runtimeCloakMat != null)
                return;

            if (_stealthCloakMaterial != null)
            {
                _runtimeCloakMat = new Material(_stealthCloakMaterial) { name = "Nemesis_StealthCloak_Runtime" };
                return;
            }

            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            if (shader == null)
                return;

            _runtimeCloakMat = new Material(shader) { name = "Nemesis_StealthCloak_Default" };
            ConfigureTransparentHdrpLit(_runtimeCloakMat);
        }

        public static void ConfigureTransparentHdrpLit(Material mat)
        {
            if (mat == null)
                return;

            mat.SetFloat("_SurfaceType", 1f);      // Transparent
            mat.SetFloat("_BlendMode", 0f);        // Alpha
            mat.SetFloat("_SrcBlend", 1f);
            mat.SetFloat("_DstBlend", 10f);
            mat.SetFloat("_DstBlend2", 10f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_AlphaCutoffEnable", 0f);
            mat.SetFloat("_Smoothness", 0.92f);
            mat.SetFloat("_Metallic", 0.15f);
            mat.SetFloat("_CullMode", 2f);
            mat.SetFloat("_EmissiveColorMode", 1f);
            mat.SetFloat("_EmissiveExposureWeight", 0.25f);
            mat.SetFloat("_RefractionModel", 2f);  // Thin refraction glass shimmer
            mat.SetFloat("_Ior", 1.08f);
            mat.SetFloat("_TransmittanceColorMode", 0f);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
            mat.EnableKeyword("_DISABLE_SSR_TRANSPARENT");
            mat.EnableKeyword("_REFRACTION_THIN");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 3000;
        }

        private void UpdateRuntimeCloakMaterial(float cloak)
        {
            if (_runtimeCloakMat == null)
                return;

            // Predator-style optical camo:
            // - At steady StalkCloakAmount (~0.84): subtle glassy translucent silhouette (~0.13 alpha, faint hex glint)
            // - During active decloak/cloak phase shifts (|cloak - target| > 0.03): bright cyan hexagonal surge!
            float alpha = Mathf.Lerp(0.88f, 0.05f, Mathf.SmoothStep(0f, 1f, cloak));
            Color baseCol = new Color(_cloakTint.r, _cloakTint.g, _cloakTint.b, alpha);
            _runtimeCloakMat.SetColor(BaseColorProp, baseCol);
            _runtimeCloakMat.SetColor(ColorProp, baseCol);

            bool activelyShifting = Mathf.Abs(_cloakAmount - _targetCloakAmount) > 0.025f;
            float phaseBell = Mathf.Sin(Mathf.Clamp01(cloak) * Mathf.PI);
            float emissionMul = activelyShifting
                ? phaseBell * _cloakEmissionStrength
                : 0.25f * (1f - cloak); // Very subtle ghostly edge glint while silently peeking in stealth

            Color emissive = _cloakEdgeEmission * emissionMul;
            _runtimeCloakMat.SetColor(EmissiveColorProp, emissive);
            _runtimeCloakMat.SetColor(EmissiveColorLdrProp, _cloakEdgeEmission * Mathf.Clamp01(emissionMul * 0.25f));
        }

        private void ApplyCloakMaterials()
        {
            if (_runtimeCloakMat == null || _renderers == null)
                return;

            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null || !_originalMaterials.TryGetValue(r, out Material[] orig))
                    continue;

                if (!_cloakMaterialArrays.TryGetValue(r, out Material[] cloakArr) || cloakArr.Length != orig.Length)
                {
                    cloakArr = new Material[orig.Length];
                    for (int m = 0; m < cloakArr.Length; m++)
                        cloakArr[m] = _runtimeCloakMat;
                    _cloakMaterialArrays[r] = cloakArr;
                }

                r.sharedMaterials = cloakArr;
            }

            _usingCloakMaterials = true;
        }

        private void RestoreOriginalMaterials()
        {
            if (!_usingCloakMaterials)
                return;

            foreach (KeyValuePair<Renderer, Material[]> pair in _originalMaterials)
            {
                if (pair.Key != null && pair.Value != null)
                    pair.Key.sharedMaterials = pair.Value;
            }

            _usingCloakMaterials = false;
        }
    }
}
