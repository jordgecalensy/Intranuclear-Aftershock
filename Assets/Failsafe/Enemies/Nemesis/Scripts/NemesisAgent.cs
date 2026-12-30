using System;
using Failsafe.Enemies.Nemesis.States;
using Failsafe.Player.View;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem.Targets;
using Failsafe.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.AI;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Standalone AI agent for Nemesis (CSM-9X).
    /// Separate from standard Enemy.cs due to its unique lifecycle (stalking visits, provocation memory,
    /// no standard HP death, flashbang-only permanent burnout), while reusing BehaviorStateMachine,
    /// EnemyMovement, MeleeHitbox, ScreenFlashEffect, and decoupled effect/save interfaces.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NemesisAgent : MonoBehaviour,
        IFlashbangTarget,
        IEmpTarget,
        IDisableableAgent,
        IStasisLock,
        IDamageable,
        ICombatThreatSource
    {
        [Header("Configuration")]
        [SerializeField] private NemesisConfig _config;

        [Header("Scene / Prefab Components")]
        [SerializeField] private NavMeshAgent _navMeshAgent;
        [SerializeField] private Rigidbody _rigidbody;
        [SerializeField] private NemesisAnimator _animator;
        [SerializeField] private NemesisCloakController _cloak;
        [SerializeField] private PlayerGazeSensor _gaze;
        [SerializeField] private NemesisHeadLookController _headLook;
        [SerializeField] private MeleeHitbox[] _meleeHitboxes;
        [SerializeField] private Transform _chestEmitterTransform;

        private EnemyMovement _movement;
        private NemesisStateContext _stateContext;
        private BehaviorStateMachine _stateMachine;

        // States
        private NemesisAppearState _appearState;
        private NemesisStalkState _stalkState;
        private NemesisEvadeStealthState _evadeStealthState;
        private NemesisFlashEscapeState _flashEscapeState;
        private NemesisAmbushState _ambushState;
        private NemesisChaseState _chaseState;
        private NemesisCombatAttackState _combatAttackState;
        private NemesisVanishState _vanishState;
        private NemesisFlashBurnoutState _burnoutState;
        private NemesisDisabledState _disabledState;

        private CombatThreatRegistry _threatRegistry;
        private IDisposable _threatRegistration;

        private bool _initialized;
        private bool _visitActive;
        private bool _isHuntEncounter;
        private bool _isBurnedOut;
        private float _huntRemainingSeconds;

        public NemesisConfig Config => _config;
        public NemesisAnimator Animator => _animator;
        public NemesisCloakController Cloak => _cloak;
        public PlayerGazeSensor Gaze => _gaze;
        public NemesisHeadLookController HeadLook => _headLook;
        public NemesisStalkState StalkState => _stalkState;
        public BehaviorStateMachine StateMachine => _stateMachine;
        public BehaviorState CurrentState => _stateMachine?.CurrentState;
        public bool HasActiveNavMesh => _navMeshAgent != null && _navMeshAgent.enabled && _navMeshAgent.isOnNavMesh;
        public bool IsVisitActive => _visitActive;
        public bool IsHuntEncounter => _isHuntEncounter;
        public bool IsBurnedOut => _isBurnedOut;
        public float HuntRemainingSeconds => _huntRemainingSeconds;
        public bool IsHuntExpired => _huntRemainingSeconds <= 0f;

        public Vector3 ChestEmitterPosition => _chestEmitterTransform != null
            ? _chestEmitterTransform.position
            : transform.position + Vector3.up * 1.45f;

        public bool IsInHuntCombat
        {
            get
            {
                if (!_visitActive || _isBurnedOut || _stateMachine == null)
                    return false;

                BehaviorState current = _stateMachine.CurrentState;
                return current == _ambushState ||
                       current == _chaseState ||
                       current == _combatAttackState ||
                       (_isHuntEncounter && current == _disabledState);
            }
        }

        public event Action ProvocationTriggered;
        public event Action VisitCompleted;
        public event Action BurnoutStarted;
        public event Action PermanentBurnoutCompleted;
        public event Action<IDamage> NormalDamageAbsorbed;

        /// <summary>
        /// Optional predicate supplied by NemesisDirector: when true on gaze escalation, Nemesis skips
        /// another flash escape and immediately transforms into combat ambush on the spot.
        /// </summary>
        public Func<bool> ShouldTransformOnProvocation { get; set; }

        private void Awake()
        {
            ResolveComponents();
            if (_config != null)
                Initialize(_config);
        }

        private void OnEnable()
        {
            RegisterThreatSourceIfNeeded();
        }

        private void OnDisable()
        {
            UnregisterThreatSource();
            EndAllHitboxes();
        }

        private void OnDestroy()
        {
            UnregisterThreatSource();
        }

        private void Update()
        {
            if (!_visitActive || !_initialized)
                return;

            Tick(Time.deltaTime);
        }

        public void Initialize(NemesisConfig config)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            if (_initialized && _config == config)
                return;

            _stateMachine?.Reset();
            _config = config;
            ResolveComponents();

            if (_navMeshAgent != null)
                _movement = new EnemyMovement(transform, _navMeshAgent, _rigidbody, this, useRootMotion: false);

            ConfigureMeleeHitboxes();

            _stateContext = new NemesisStateContext(
                this,
                _config,
                transform,
                _movement,
                _animator,
                _cloak,
                _gaze,
                _headLook,
                _meleeHitboxes);

            BuildStateGraph();
            _initialized = true;
        }

        public void AttachThreatRegistry(CombatThreatRegistry threatRegistry)
        {
            if (ReferenceEquals(_threatRegistry, threatRegistry))
                return;

            UnregisterThreatSource();
            _threatRegistry = threatRegistry;
            RegisterThreatSourceIfNeeded();
        }

        public void BindPlayer(PlayerView playerView, Camera playerCamera = null)
        {
            ResolveComponents();
            _gaze?.BindPlayer(playerView, playerCamera);
        }

        public void BeginReconVisit(Vector3 spawnPosition, Quaternion spawnRotation)
        {
            EnsureInitialized();
            if (_isBurnedOut)
                return;

            _isHuntEncounter = false;
            _huntRemainingSeconds = 0f;
            _visitActive = true;

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            WarpOrPlace(spawnPosition, spawnRotation);
            _gaze?.ResetGaze();
            _cloak?.ResetVisuals();
            _stateMachine.SetInitState(_appearState);
            RegisterThreatSourceIfNeeded();
        }

        public void BeginHuntAmbush(Vector3 spawnPosition, Quaternion spawnRotation)
        {
            EnsureInitialized();
            if (_isBurnedOut)
                return;

            _isHuntEncounter = true;
            _huntRemainingSeconds = Mathf.Max(1f, _config.HuntChaseDuration);
            _visitActive = true;

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            WarpOrPlace(spawnPosition, spawnRotation);
            _gaze?.ResetGaze();
            _cloak?.ResetVisuals();
            _stateMachine.SetInitState(_ambushState);
            RegisterThreatSourceIfNeeded();
        }

        public void AbortVisitImmediate(bool deactivateGameObject = true)
        {
            _visitActive = false;
            _isHuntEncounter = false;
            _huntRemainingSeconds = 0f;
            _stateMachine?.Reset();
            if (_disabledState != null) _disabledState.HeldByStasis = false;
            _movement?.Stop();
            EndAllHitboxes();
            _cloak?.ResetVisuals();

            if (deactivateGameObject && gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void ResetBurnoutForRunRestore()
        {
            _isBurnedOut = false;
            _stateMachine?.Reset();
            if (_initialized)
                BuildStateGraph();
        }

        /// <summary>
        /// Deterministic per-step update (called by Unity Update and directly by EditMode tests).
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!_initialized || !_visitActive || _stateMachine == null)
                return;

            float dt = Mathf.Max(0f, deltaTime);
            _stateContext.DeltaTime = dt;
            _cloak?.Tick(dt);
            _gaze?.Tick(_config, dt);
            _stateMachine.Update();
            _movement?.HandleRotationAndMovement();
        }

        public void TickHuntTimer(float deltaTime)
        {
            if (!_isHuntEncounter)
                return;

            _huntRemainingSeconds = Mathf.Max(0f, _huntRemainingSeconds - Mathf.Max(0f, deltaTime));
        }

        public float GetHorizontalDistanceToPlayer()
        {
            Transform player = _gaze != null ? _gaze.PlayerTransform : null;
            if (player == null)
                return float.PositiveInfinity;

            Vector3 delta = player.position - transform.position;
            delta.y = 0f;
            return delta.magnitude;
        }

        public bool IsPlayerWithinAttackRange()
        {
            if (_config == null)
                return false;

            float maxRange = Mathf.Max(_config.ImpaleRange, _config.SlashComboRange);
            return GetHorizontalDistanceToPlayer() <= maxRange && HasClearStrikeLine();
        }

        internal Vector3 StrikeOrigin => transform.position + Vector3.up * 1.35f;

        internal bool HasClearStrikeLine()
        {
            const float maxStrikeVerticalDelta = 2.2f;
            Transform player = _gaze != null ? _gaze.PlayerTransform : null;
            if (player == null || Mathf.Abs(player.position.y - transform.position.y) > maxStrikeVerticalDelta)
                return false;

            return NemesisCoverPeekSolver.IsSegmentClear(
                StrikeOrigin, player.position + Vector3.up * 1.15f,
                _config.ObstructionMask.value, transform, player);
        }

        internal void NotifyProvocationTriggered()
        {
            ProvocationTriggered?.Invoke();
        }

        internal void CompleteCurrentVisit()
        {
            if (!_visitActive)
                return;

            _visitActive = false;
            _isHuntEncounter = false;
            _movement?.Stop();
            EndAllHitboxes();

            if (gameObject.activeSelf)
                gameObject.SetActive(false);

            VisitCompleted?.Invoke();
        }

        internal void CompletePermanentBurnout()
        {
            _visitActive = false;
            _isHuntEncounter = false;
            _isBurnedOut = true;
            _movement?.Stop();
            EndAllHitboxes();

            if (gameObject.activeSelf)
                gameObject.SetActive(false);

            PermanentBurnoutCompleted?.Invoke();
        }

        // --- Decoupled Gameplay Interfaces ---

        public void OnFlashbangDetonated(Vector3 origin, float radius, float duration)
        {
            if (!_initialized || !_visitActive || _isBurnedOut)
                return;

            _isBurnedOut = true;
            _stateMachine.ForseChangeState<NemesisFlashBurnoutState>();
            BurnoutStarted?.Invoke();
        }

        public void OnEmpHit(Vector3 impactDirection, float duration)
        {
            if (!_initialized || !_visitActive || _isBurnedOut)
                return;

            float empDuration = Mathf.Max(duration, _config != null ? _config.EmpCloakDisableDuration : 5f);
            _cloak?.SuppressCloakByEmp(empDuration);
        }

        public void DisableAgent(float? duration = null)
        {
            if (!_initialized || !_visitActive || _isBurnedOut)
                return;

            _stateMachine.ForseChangeState<NemesisDisabledState>(duration);
        }

        public void SetStasisLock(bool held)
        {
            if (_disabledState == null || (held && (!_visitActive || _isBurnedOut)))
                return;

            _disabledState.HeldByStasis = held;
            if (held) DisableAgent(0f);
        }

        public void TakeDamage(IDamage damage)
        {
            // By design Nemesis cannot be killed by ordinary firearms/melee — only brief optical flicker feedback.
            if (!_visitActive || _isBurnedOut)
                return;

            if (_cloak != null && _cloak.CloakAmount > 0.1f)
            {
                _cloak.SetCloakImmediate(Mathf.Max(0f, _cloak.CloakAmount - 0.35f));
            }

            NormalDamageAbsorbed?.Invoke(damage);
        }

        public bool IsThreatActive(out string reason)
        {
            if (IsInHuntCombat)
            {
                reason = "Cannot save while hunted by Nemesis.";
                return true;
            }

            reason = null;
            return false;
        }

        // --- Private Setup ---

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            if (_config == null)
                throw new InvalidOperationException("NemesisAgent requires a NemesisConfig before starting a visit.");

            Initialize(_config);
        }

        private void ResolveComponents()
        {
            if (_navMeshAgent == null)
                _navMeshAgent = GetComponent<NavMeshAgent>();
            if (_rigidbody == null)
                _rigidbody = GetComponent<Rigidbody>();
            if (_animator == null)
                _animator = GetComponent<NemesisAnimator>() ?? GetComponentInChildren<NemesisAnimator>(true);
            if (_cloak == null)
                _cloak = GetComponent<NemesisCloakController>() ?? GetComponentInChildren<NemesisCloakController>(true);
            if (_gaze == null)
                _gaze = GetComponent<PlayerGazeSensor>() ?? GetComponentInChildren<PlayerGazeSensor>(true);
            if (_headLook == null)
            {
                _headLook = GetComponent<NemesisHeadLookController>() ?? GetComponentInChildren<NemesisHeadLookController>(true);
                if (_headLook == null)
                    _headLook = gameObject.AddComponent<NemesisHeadLookController>();
            }
            if (_meleeHitboxes == null || _meleeHitboxes.Length == 0)
                _meleeHitboxes = GetComponentsInChildren<MeleeHitbox>(true);
        }

        private void ConfigureMeleeHitboxes()
        {
            if (_meleeHitboxes == null)
                return;

            for (int i = 0; i < _meleeHitboxes.Length; i++)
            {
                MeleeHitbox hitbox = _meleeHitboxes[i];
                if (hitbox == null)
                    continue;

                hitbox.ConfigureOwner(
                    transform,
                    () => _visitActive && !_isBurnedOut && isActiveAndEnabled,
                    () => _config != null ? _config.ImpaleDamage : 0f);
            }
        }

        private void BuildStateGraph()
        {
            _appearState = new NemesisAppearState(_stateContext);
            _stalkState = new NemesisStalkState(_stateContext);
            _evadeStealthState = new NemesisEvadeStealthState(_stateContext);
            _flashEscapeState = new NemesisFlashEscapeState(_stateContext);
            _ambushState = new NemesisAmbushState(_stateContext);
            _chaseState = new NemesisChaseState(_stateContext);
            _combatAttackState = new NemesisCombatAttackState(_stateContext);
            _vanishState = new NemesisVanishState(_stateContext);
            _burnoutState = new NemesisFlashBurnoutState(_stateContext);
            _disabledState = new NemesisDisabledState(_stateContext);

            // Recon branch
            bool IsPointBlankCornered()
            {
                bool empSuppressed = _cloak != null && _cloak.IsCloakSuppressedByEmp;
                return !empSuppressed && _gaze != null && _gaze.IsPlayerInCloseProximity;
            }

            void EscalateOnSpotToHunt()
            {
                _isHuntEncounter = true;
                _huntRemainingSeconds = Mathf.Max(1f, _config.HuntChaseDuration);
                NotifyProvocationTriggered();
            }

            _appearState.AddTransition(
                _ambushState,
                () => IsPointBlankCornered() &&
                      ShouldTransformOnProvocation != null &&
                      ShouldTransformOnProvocation(),
                EscalateOnSpotToHunt,
                priority: 30);
            _appearState.AddTransition(_flashEscapeState, IsPointBlankCornered, priority: 25);
            _appearState.AddTransition(_stalkState, () => _appearState.IsFinished, priority: 10);

            _stalkState.AddTransition(
                _ambushState,
                () => IsPointBlankCornered() &&
                      ShouldTransformOnProvocation != null &&
                      ShouldTransformOnProvocation(),
                EscalateOnSpotToHunt,
                priority: 35);
            _stalkState.AddTransition(_flashEscapeState, IsPointBlankCornered, priority: 30);
            _stalkState.AddTransition(
                _evadeStealthState,
                () => _gaze != null && _gaze.HasConfirmedSpot,
                priority: 20);
            _stalkState.AddTransition(_vanishState, () => _stalkState.IsVisitExpired, priority: 10);

            _evadeStealthState.AddTransition(
                _ambushState,
                () => _evadeStealthState.ShouldTriggerFlash &&
                      ShouldTransformOnProvocation != null &&
                      ShouldTransformOnProvocation(),
                EscalateOnSpotToHunt,
                priority: 25);
            _evadeStealthState.AddTransition(
                _flashEscapeState,
                () => _evadeStealthState.ShouldTriggerFlash,
                priority: 20);
            _evadeStealthState.AddTransition(
                _vanishState,
                () => _evadeStealthState.ReadyToVanish,
                priority: 10);

            _flashEscapeState.AddTransition(
                _evadeStealthState,
                () => _flashEscapeState.IsAborted,
                () => _gaze?.ResetGaze(),
                priority: 20);
            _flashEscapeState.AddTransition(
                _vanishState,
                () => _flashEscapeState.IsCompleted,
                priority: 10);

            // Hunt / Ambush branch
            _ambushState.AddTransition(
                _combatAttackState,
                () => _ambushState.IsFinished && IsPlayerWithinAttackRange(),
                priority: 20);
            _ambushState.AddTransition(
                _chaseState,
                () => _ambushState.IsFinished,
                priority: 10);

            _chaseState.AddTransition(_vanishState, () => IsHuntExpired, priority: 30);
            _chaseState.AddTransition(
                _combatAttackState,
                () => IsPlayerWithinAttackRange(),
                priority: 20);

            _combatAttackState.AddTransition(
                _vanishState,
                () => IsHuntExpired && _combatAttackState.IsAttackAnimationFinished,
                priority: 30);
            _combatAttackState.AddTransition(
                _chaseState,
                () => _combatAttackState.IsDone,
                priority: 10);

            _stateMachine = new BehaviorStateMachine(new System.Collections.Generic.List<BehaviorForcedState>
            {
                _burnoutState,
                _disabledState
            });
        }

        private void WarpOrPlace(Vector3 position, Quaternion rotation)
        {
            if (_navMeshAgent != null && _navMeshAgent.enabled && _navMeshAgent.isOnNavMesh)
            {
                _navMeshAgent.Warp(position);
                transform.rotation = rotation;
            }
            else
            {
                transform.SetPositionAndRotation(position, rotation);
            }
        }

        private void EndAllHitboxes()
        {
            if (_meleeHitboxes == null)
                return;

            for (int i = 0; i < _meleeHitboxes.Length; i++)
                _meleeHitboxes[i]?.EndSwing();
        }

        private void RegisterThreatSourceIfNeeded()
        {
            if (_threatRegistry != null && _threatRegistration == null && isActiveAndEnabled)
                _threatRegistration = _threatRegistry.Register(this);
        }

        private void UnregisterThreatSource()
        {
            _threatRegistration?.Dispose();
            _threatRegistration = null;
        }

        private void OnDrawGizmosSelected()
        {
            if (_stalkState != null && _stalkState.TargetCoverPosition.HasValue)
            {
                Gizmos.color = _stalkState.IsPeekingFromCover ? Color.cyan : Color.yellow;
                Gizmos.DrawWireSphere(_stalkState.TargetCoverPosition.Value + Vector3.up * 0.25f, 0.35f);
            }

            if (_headLook != null && _gaze != null && _gaze.PlayerCamera != null)
            {
                Gizmos.color = _stalkState != null && !_stalkState.HasClearHeadSight ? Color.red : Color.green;
                Gizmos.DrawLine(_headLook.HeadWorldPosition, _gaze.PlayerCamera.transform.position);
            }
        }
    }
}
