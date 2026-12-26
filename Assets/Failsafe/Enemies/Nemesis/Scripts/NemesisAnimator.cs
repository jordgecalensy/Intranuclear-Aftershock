using System;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Dedicated Animator controller wrapper strictly for Nemesis (CSM-9X)'s 12 clips
    /// and frame-exact Animation Events (f08, f15, f18, f29, f54).
    /// </summary>
    public sealed class NemesisAnimator : MonoBehaviour
    {
        public const float IdleReconDuration = 3.00f;
        public const float StealthEnterDuration = 2.50f;
        public const float StealthExitDuration = 1.80f;
        public const float FlashChargeDuration = 2.40f;
        public const float FlashFireDuration = 1.60f;
        public const float TransformToCombatDuration = 2.20f;
        public const float AttackImpaleDuration = 1.50f;
        public const float AttackSlashComboDuration = 1.80f;
        public const float StunFlashBurnoutDuration = 2.50f;

        public const int UpperBodyLayerIndex = 1;

        public static readonly int StateIdleRecon = Animator.StringToHash("Base Layer.Nemesis_Idle_Recon");
        public static readonly int StateWalkStalk = Animator.StringToHash("Base Layer.Nemesis_Walk_Stalk");
        public static readonly int StateStealthEnter = Animator.StringToHash("Base Layer.Nemesis_Stealth_Enter");
        public static readonly int StateStealthExit = Animator.StringToHash("Base Layer.Nemesis_Stealth_Exit");
        public static readonly int StateFlashCharge = Animator.StringToHash("Base Layer.Nemesis_Flash_Charge");
        public static readonly int StateFlashFire = Animator.StringToHash("Base Layer.Nemesis_Flash_Fire");
        public static readonly int StateTransformToCombat = Animator.StringToHash("Base Layer.Nemesis_Transform_ToCombat");
        public static readonly int StateIdleCombat = Animator.StringToHash("Base Layer.Nemesis_Idle_Combat");
        public static readonly int StateRunChase = Animator.StringToHash("Base Layer.Nemesis_Run_Chase");
        public static readonly int StateAttackImpale = Animator.StringToHash("Base Layer.Nemesis_Attack_Impale");
        public static readonly int StateAttackSlashCombo = Animator.StringToHash("Base Layer.Nemesis_Attack_SlashCombo");
        public static readonly int StateStunFlashBurnout = Animator.StringToHash("Base Layer.Nemesis_Stun_FlashBurnout");

        public static readonly int StateUpperEmpty = Animator.StringToHash("UpperBody.UpperBody_Empty");
        public static readonly int StateUpperAttackImpale = Animator.StringToHash("UpperBody.Nemesis_Attack_Impale");
        public static readonly int StateUpperAttackSlashCombo = Animator.StringToHash("UpperBody.Nemesis_Attack_SlashCombo");

        public static readonly int ParamLocomotionSpeed = Animator.StringToHash("LocomotionSpeed");
        public static readonly int ParamActionSpeed = Animator.StringToHash("ActionSpeed");

        [SerializeField] private Animator _animator;

        private int _currentStateHash;
        private float _upperBodyWeight;
        private float _upperBodyTargetWeight;
        private float _upperBodyBlendSpeed = 12f;
        private bool _upperBodyActive;
        private bool _paused;

        public Animator UnityAnimator => _animator;
        public bool IsUpperBodyAttackActive => _upperBodyActive;

        // Animation Events fired by the 12 Nemesis clips
        public event Action StealthCloakStarted;       // Stealth_Enter f54
        public event Action StealthEnterFinished;      // Stealth_Enter f74
        public event Action StealthExitFinished;       // Stealth_Exit f53
        public event Action FlashChargeFinished;       // Flash_Charge f71
        public event Action FlashFireDetonated;        // Flash_Fire f08
        public event Action FlashFireFinished;         // Flash_Fire f47
        public event Action TransformFinished;         // Transform_ToCombat f65
        public event Action MeleeHitWindowOpened;      // Impale f15; SlashCombo f13, f27
        public event Action MeleeHitWindowClosed;      // Impale f24; SlashCombo f19, f34
        public event Action MeleeAttackFinished;       // Impale f44; SlashCombo f53
        public event Action BurnoutBladesStowed;       // Stun_FlashBurnout f18
        public event Action BurnoutFinished;           // Stun_FlashBurnout f74

        private void Awake()
        {
            if (_animator == null)
                _animator = GetComponent<Animator>();
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);
        }

        private void Update()
        {
            if (_paused || _animator == null || !_animator.isActiveAndEnabled || _animator.layerCount <= UpperBodyLayerIndex)
                return;

            if (!Mathf.Approximately(_upperBodyWeight, _upperBodyTargetWeight))
            {
                _upperBodyWeight = Mathf.MoveTowards(_upperBodyWeight, _upperBodyTargetWeight, _upperBodyBlendSpeed * Time.deltaTime);
                _animator.SetLayerWeight(UpperBodyLayerIndex, _upperBodyWeight);

                if (_upperBodyWeight <= 0.001f && _upperBodyTargetWeight <= 0f)
                {
                    _upperBodyWeight = 0f;
                    _animator.SetLayerWeight(UpperBodyLayerIndex, 0f);
                    _animator.Play(StateUpperEmpty, UpperBodyLayerIndex, 0f);
                }
            }
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (_animator != null)
                _animator.speed = paused ? 0f : 1f;
        }

        public void PlayIdleRecon(float crossFade = 0.15f)
        {
            StopUpperBodyAction(immediate: false);
            PlayLoopState(StateIdleRecon, 1f, crossFade);
        }

        public void PlayWalkStalk(float currentMoveSpeed, float baseClipSpeed = 0.74f, float crossFade = 0.12f)
        {
            StopUpperBodyAction(immediate: false);
            float speedMul = Mathf.Clamp(currentMoveSpeed / Mathf.Max(0.1f, baseClipSpeed), 0.6f, 2.2f);
            PlayLoopState(StateWalkStalk, speedMul, crossFade);
        }

        public void PlayIdleCombat(float crossFade = 0.12f) => PlayLoopState(StateIdleCombat, 1f, crossFade);

        public void PlayRunChase(float currentMoveSpeed, float baseClipSpeed = 3.16f, float crossFade = 0.1f)
        {
            float speedMul = Mathf.Clamp(currentMoveSpeed / Mathf.Max(0.1f, baseClipSpeed), 0.75f, 2.0f);
            PlayLoopState(StateRunChase, speedMul, crossFade);
        }

        public void PlayStealthEnter(float speed = 1f) => PlayFullBodyOneShot(StateStealthEnter, speed, 0.12f);
        public void PlayStealthExit(float speed = 1f) => PlayFullBodyOneShot(StateStealthExit, speed, 0.05f);
        public void PlayFlashCharge(float speed = 1f) => PlayFullBodyOneShot(StateFlashCharge, speed, 0.1f);
        public void PlayFlashFire(float speed = 1f) => PlayFullBodyOneShot(StateFlashFire, speed, 0.04f);
        public void PlayTransformToCombat(float speed = 1f) => PlayFullBodyOneShot(StateTransformToCombat, speed, 0.05f);
        public void PlayAttackImpale(float speed = 1f) => PlayFullBodyOneShot(StateAttackImpale, speed, 0.08f);
        public void PlayAttackSlashCombo(float speed = 1f) => PlayFullBodyOneShot(StateAttackSlashCombo, speed, 0.08f);
        public void PlayStunFlashBurnout(float speed = 1f) => PlayFullBodyOneShot(StateStunFlashBurnout, speed, 0.04f);

        /// <summary>
        /// Plays Impale on the UpperBody masked layer while Base Layer keeps driving lower-body running/idle!
        /// </summary>
        public void PlayUpperBodyAttackImpale(float speed = 1f) => PlayUpperBodyOneShot(StateUpperAttackImpale, StateAttackImpale, speed, 0.06f);

        /// <summary>
        /// Plays SlashCombo on the UpperBody masked layer while Base Layer keeps driving lower-body running/idle!
        /// </summary>
        public void PlayUpperBodyAttackSlashCombo(float speed = 1f) => PlayUpperBodyOneShot(StateUpperAttackSlashCombo, StateAttackSlashCombo, speed, 0.06f);

        public void StopUpperBodyAction(bool immediate = false)
        {
            _upperBodyActive = false;
            _upperBodyTargetWeight = 0f;
            _upperBodyBlendSpeed = 9f;

            if (_animator == null || !_animator.isActiveAndEnabled || _animator.layerCount <= UpperBodyLayerIndex)
                return;

            if (immediate)
            {
                _upperBodyWeight = 0f;
                _animator.SetLayerWeight(UpperBodyLayerIndex, 0f);
                _animator.Play(StateUpperEmpty, UpperBodyLayerIndex, 0f);
            }
        }

        private void PlayLoopState(int stateHash, float speedMultiplier, float crossFade)
        {
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
                return;

            if (!_paused)
                _animator.speed = 1f;

            _animator.SetFloat(ParamLocomotionSpeed, Mathf.Max(0.05f, speedMultiplier));
            if (_currentStateHash == stateHash)
                return;

            _currentStateHash = stateHash;
            _animator.CrossFadeInFixedTime(stateHash, crossFade, 0, 0f);
        }

        private void PlayFullBodyOneShot(int stateHash, float speedMultiplier, float crossFade)
        {
            StopUpperBodyAction(immediate: true);
            _currentStateHash = stateHash;
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
                return;

            if (!_paused)
                _animator.speed = 1f;

            _animator.SetFloat(ParamActionSpeed, Mathf.Max(0.05f, speedMultiplier));
            _animator.CrossFadeInFixedTime(stateHash, crossFade, 0, 0f);
        }

        private void PlayUpperBodyOneShot(int upperStateHash, int fallbackBaseHash, float speedMultiplier, float crossFade)
        {
            _upperBodyActive = true;

            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
                return;

            if (_animator.layerCount <= UpperBodyLayerIndex)
            {
                PlayFullBodyOneShot(fallbackBaseHash, speedMultiplier, crossFade);
                return;
            }

            if (!_paused)
                _animator.speed = 1f;

            _animator.SetFloat(ParamActionSpeed, Mathf.Max(0.05f, speedMultiplier));
            _upperBodyTargetWeight = 1f;
            _upperBodyBlendSpeed = 14f;
            _upperBodyWeight = Mathf.Max(_upperBodyWeight, 0.35f);
            _animator.SetLayerWeight(UpperBodyLayerIndex, _upperBodyWeight);
            _animator.CrossFadeInFixedTime(upperStateHash, crossFade, UpperBodyLayerIndex, 0f);
        }

        // Animation Event receiver hooks (exact method names baked into Nemesis.controller clips)
        public void OnStealthCloakStart() => StealthCloakStarted?.Invoke();
        public void OnStealthEnterFinished() => StealthEnterFinished?.Invoke();
        public void OnStealthExitFinished() => StealthExitFinished?.Invoke();
        public void OnFlashChargeFinished() => FlashChargeFinished?.Invoke();
        public void OnFlashFireDetonate() => FlashFireDetonated?.Invoke();
        public void OnFlashFireFinished() => FlashFireFinished?.Invoke();
        public void OnTransformFinished() => TransformFinished?.Invoke();
        public void OnMeleeHitWindowOpen() => MeleeHitWindowOpened?.Invoke();
        public void OnMeleeHitWindowClose() => MeleeHitWindowClosed?.Invoke();
        public void OnMeleeAttackFinished() => MeleeAttackFinished?.Invoke();
        public void OnBurnoutBladesStowed() => BurnoutBladesStowed?.Invoke();
        public void OnBurnoutFinished() => BurnoutFinished?.Invoke();
    }
}
