using System;
using Cysharp.Threading.Tasks;
using Failsafe.Player.View;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.AI;
using VContainer;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Scene-level director controlling Nemesis's persistent run memory, 5-minute initial lockout,
    /// trigger-zone recon visits, provocation escalation (Recon -> Hunt Mode), timed automatic ambushes,
    /// NavMesh spawn placement, and RunCheckpointData save/restore participation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NemesisDirector : MonoBehaviour, IRunSaveParticipant
    {
        private const int NemesisRestoreOrder = 450;

        [Header("Configuration & Prefab")]
        [SerializeField] private NemesisConfig _config;
        [SerializeField] private NemesisAgent _nemesisPrefab;
        [SerializeField] private bool _useNavMeshPlacement = true;

        private NemesisAgent _pooledAgent;
        private PlayerView _playerView;
        private Camera _playerCamera;
        private CombatThreatRegistry _threatRegistry;
        private RunSaveParticipantRegistry _saveParticipantRegistry;
        private IDisposable _saveRegistration;

        private float _graceElapsedSeconds;
        private float _reconCooldownRemaining;
        private float _huntReturnTimer;
        private NavMeshPath _huntPath;
        private int _provocationCount;
        private bool _isHuntMode;
        private bool _isPermanentlyBurnedOut;

        public static NemesisDirector Instance { get; private set; }

        public string ParticipantId => RunSaveParticipantIds.Nemesis;
        public int RestoreOrder => NemesisRestoreOrder;

        public NemesisConfig Config => _config;
        public NemesisAgent ActiveAgent => _pooledAgent;
        public float GraceElapsedSeconds => _graceElapsedSeconds;
        public bool IsGracePeriodElapsed => _config != null && _graceElapsedSeconds >= _config.InitialLockoutSeconds;
        public int ProvocationCount => _provocationCount;
        public bool IsHuntMode => _isHuntMode;
        public bool IsPermanentlyBurnedOut => _isPermanentlyBurnedOut;
        public bool HasActiveEncounter => _pooledAgent != null && _pooledAgent.IsVisitActive;
        public float HuntReturnTimer => _huntReturnTimer;

        public event Action<int> ProvocationCountChanged;
        public event Action HuntModeActivated;
        public event Action PermanentlyBurnedOut;

        public void BindServices(
            CombatThreatRegistry threatRegistry,
            RunSaveParticipantRegistry saveParticipantRegistry)
        {
            _threatRegistry = threatRegistry;
            _pooledAgent?.AttachThreatRegistry(_threatRegistry);

            if (_saveRegistration != null)
            {
                _saveRegistration.Dispose();
                _saveRegistration = null;
            }

            _saveParticipantRegistry = saveParticipantRegistry;
            if (_saveParticipantRegistry != null && isActiveAndEnabled)
                _saveRegistration = _saveParticipantRegistry.Register(this);
        }

        public void ConfigureRuntime(
            NemesisConfig config,
            NemesisAgent existingOrPrefabAgent,
            bool agentIsSceneInstance = false,
            bool useNavMeshPlacement = true)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _useNavMeshPlacement = useNavMeshPlacement;

            if (agentIsSceneInstance)
            {
                DetachPooledAgent();
                _pooledAgent = existingOrPrefabAgent;
                AttachPooledAgent();
            }
            else
            {
                _nemesisPrefab = existingOrPrefabAgent;
            }
        }

        public void BindPlayer(PlayerView playerView, Camera playerCamera = null)
        {
            _playerView = playerView;
            _playerCamera = playerCamera != null
                ? playerCamera
                : (playerView != null && playerView.PlayerCamera != null
                    ? playerView.PlayerCamera.GetComponent<Camera>()
                    : null);
            _pooledAgent?.BindPlayer(_playerView, _playerCamera);
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
        }

        private void OnEnable()
        {
            if (_saveParticipantRegistry != null && _saveRegistration == null)
                _saveRegistration = _saveParticipantRegistry.Register(this);
        }

        private void OnDisable()
        {
            _saveRegistration?.Dispose();
            _saveRegistration = null;
        }

        private void OnDestroy()
        {
            DetachPooledAgent();
            _saveRegistration?.Dispose();
            _saveRegistration = null;
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>
        /// Deterministic per-step update (called by Unity Update and directly by EditMode tests).
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (_config == null || _isPermanentlyBurnedOut)
                return;

            float dt = Mathf.Max(0f, deltaTime);
            _graceElapsedSeconds += dt;

            if (HasActiveEncounter)
                return;

            if (_reconCooldownRemaining > 0f)
                _reconCooldownRemaining = Mathf.Max(0f, _reconCooldownRemaining - dt);

            if (_isHuntMode)
            {
                _huntReturnTimer -= dt;
                if (_huntReturnTimer <= 0f)
                {
                    if (!TryStartHuntAmbush())
                        _huntReturnTimer = 2f;
                }
            }
        }

        public bool TryTriggerReconFromZone(Vector3 triggerWorldPos)
        {
            if (_config == null || _isPermanentlyBurnedOut || HasActiveEncounter)
                return false;

            if (_isHuntMode)
                return false; // Only the hunt timer can schedule the next ambush.

            if (!IsGracePeriodElapsed || _reconCooldownRemaining > 0f)
                return false;

            return SpawnReconEncounter(ignoreLockoutAndCooldown: false);
        }

        /// <summary>
        /// Spawns the next appropriate encounter according to current escalation:
        /// Recon (behind player) while below ProvocationsBeforeHunt, or Hunt Ambush (in front) once in Hunt Mode.
        /// </summary>
        public bool ForceNextEncounter()
        {
            if (_isHuntMode)
                return ForceStartHuntAmbush();

            return ForceStartReconEncounter();
        }

        public bool ForceStartReconEncounter()
        {
            return SpawnReconEncounter(ignoreLockoutAndCooldown: true);
        }

        public bool TryStartHuntAmbush()
        {
            if (_config == null || _isPermanentlyBurnedOut || HasActiveEncounter)
                return false;

            NemesisAgent agent = EnsurePooledAgent();
            if (agent == null)
                return false;

            if (!TryResolveSpawnTransform(behindPlayer: false, out Vector3 spawnPos, out Quaternion spawnRot))
                return false;

            agent.BeginHuntAmbush(spawnPos, spawnRot);
            return true;
        }

        public bool ForceStartHuntAmbush()
        {
            if (_config == null || _isPermanentlyBurnedOut)
                return false;

            if (!_isHuntMode)
            {
                _isHuntMode = true;
                _provocationCount = Mathf.Max(_provocationCount, _config.ProvocationsBeforeHunt);
                HuntModeActivated?.Invoke();
            }

            if (HasActiveEncounter)
                _pooledAgent.AbortVisitImmediate(deactivateGameObject: false);

            return TryStartHuntAmbush();
        }

        public void ResetRunState()
        {
            _graceElapsedSeconds = 0f;
            _reconCooldownRemaining = 0f;
            _huntReturnTimer = 0f;
            _provocationCount = 0;
            _isHuntMode = false;
            _isPermanentlyBurnedOut = false;

            if (_pooledAgent != null)
            {
                _pooledAgent.ResetBurnoutForRunRestore();
                _pooledAgent.AbortVisitImmediate(deactivateGameObject: true);
            }
        }

        // --- IRunSaveParticipant ---

        public void Capture(RunCheckpointData checkpoint)
        {
            if (checkpoint == null)
                throw new ArgumentNullException(nameof(checkpoint));

            checkpoint.EnsureInitialized();
            checkpoint.nemesis.hasState = true;
            checkpoint.nemesis.graceElapsedSeconds = _graceElapsedSeconds;
            checkpoint.nemesis.provocationCount = _provocationCount;
            checkpoint.nemesis.isHuntMode = _isHuntMode;
            checkpoint.nemesis.isPermanentlyBurnedOut = _isPermanentlyBurnedOut;
            checkpoint.nemesis.hasCooldownState = true;
            checkpoint.nemesis.reconCooldownRemaining = Mathf.Max(0f, _reconCooldownRemaining);
            checkpoint.nemesis.huntReturnTimer = Mathf.Max(0f, _huntReturnTimer);
        }

        public UniTask RestoreAsync(RunCheckpointData checkpoint, RunLoadContext context)
        {
            if (checkpoint == null)
                throw new ArgumentNullException(nameof(checkpoint));

            checkpoint.EnsureInitialized();
            NemesisStateData saved = checkpoint.nemesis;
            if (saved == null || !saved.hasState)
                return UniTask.CompletedTask;

            _graceElapsedSeconds = Mathf.Max(0f, saved.graceElapsedSeconds);
            _provocationCount = Mathf.Max(0, saved.provocationCount);
            _isHuntMode = saved.isHuntMode || (_config != null && _provocationCount >= _config.ProvocationsBeforeHunt);
            _isPermanentlyBurnedOut = saved.isPermanentlyBurnedOut;
            _reconCooldownRemaining = saved.hasCooldownState ? Mathf.Max(0f, saved.reconCooldownRemaining) : 0f;
            _huntReturnTimer = !_isHuntMode ? 0f :
                saved.hasCooldownState ? Mathf.Max(0f, saved.huntReturnTimer) : RollNextHuntInterval();

            if (_pooledAgent != null)
            {
                if (!_isPermanentlyBurnedOut)
                    _pooledAgent.ResetBurnoutForRunRestore();
                _pooledAgent.AbortVisitImmediate(deactivateGameObject: true);
            }

            return UniTask.CompletedTask;
        }

        // --- QA ContextMenu Helpers ---

        [ContextMenu("Debug: Force Recon Encounter Now")]
        private void DebugForceRecon() => ForceStartReconEncounter();

        [ContextMenu("Debug: Force Hunt Ambush Now")]
        private void DebugForceHunt() => ForceStartHuntAmbush();

        [ContextMenu("Debug: Simulate Flashbang Burnout")]
        private void DebugSimulateBurnout()
        {
            if (_pooledAgent != null && _pooledAgent.IsVisitActive)
                _pooledAgent.OnFlashbangDetonated(_pooledAgent.transform.position, 10f, 3f);
        }

        [ContextMenu("Debug: Reset Nemesis Run State")]
        private void DebugResetState() => ResetRunState();

        // --- Internals ---

        private bool SpawnReconEncounter(bool ignoreLockoutAndCooldown)
        {
            if (_config == null || _isPermanentlyBurnedOut)
                return false;

            if (!ignoreLockoutAndCooldown && (!IsGracePeriodElapsed || _reconCooldownRemaining > 0f || HasActiveEncounter))
                return false;

            NemesisAgent agent = EnsurePooledAgent();
            if (agent == null)
                return false;

            if (HasActiveEncounter)
                agent.AbortVisitImmediate(deactivateGameObject: false);

            if (!TryResolveSpawnTransform(behindPlayer: true, out Vector3 spawnPos, out Quaternion spawnRot))
                return false;

            agent.BeginReconVisit(spawnPos, spawnRot);
            return true;
        }

        private NemesisAgent EnsurePooledAgent()
        {
            if (_pooledAgent != null)
            {
                _pooledAgent.AttachThreatRegistry(_threatRegistry);
                if (_playerView != null || _playerCamera != null)
                    _pooledAgent.BindPlayer(_playerView, _playerCamera);
                return _pooledAgent;
            }

            if (_nemesisPrefab == null)
                return null;

            _pooledAgent = Instantiate(_nemesisPrefab, transform);
            _pooledAgent.name = _nemesisPrefab.name;
            _pooledAgent.Initialize(_config);
            AttachPooledAgent();
            _pooledAgent.gameObject.SetActive(false);
            return _pooledAgent;
        }

        private void AttachPooledAgent()
        {
            if (_pooledAgent == null)
                return;

            _pooledAgent.AttachThreatRegistry(_threatRegistry);
            if (_playerView != null || _playerCamera != null)
                _pooledAgent.BindPlayer(_playerView, _playerCamera);

            _pooledAgent.ProvocationTriggered += OnAgentProvocationTriggered;
            _pooledAgent.VisitCompleted += OnAgentVisitCompleted;
            _pooledAgent.BurnoutStarted += OnAgentBurnoutStarted;
            _pooledAgent.PermanentBurnoutCompleted += OnAgentPermanentBurnoutCompleted;
            _pooledAgent.ShouldTransformOnProvocation = () =>
                _config != null &&
                _config.TransformImmediatelyOnFinalProvocation &&
                (_isHuntMode || _provocationCount + 1 >= _config.ProvocationsBeforeHunt);
        }

        private void DetachPooledAgent()
        {
            if (_pooledAgent == null)
                return;

            _pooledAgent.ProvocationTriggered -= OnAgentProvocationTriggered;
            _pooledAgent.VisitCompleted -= OnAgentVisitCompleted;
            _pooledAgent.BurnoutStarted -= OnAgentBurnoutStarted;
            _pooledAgent.PermanentBurnoutCompleted -= OnAgentPermanentBurnoutCompleted;
            _pooledAgent.ShouldTransformOnProvocation = null;
        }

        private void OnAgentProvocationTriggered()
        {
            _provocationCount++;
            ProvocationCountChanged?.Invoke(_provocationCount);

            if (!_isHuntMode && _config != null && _provocationCount >= _config.ProvocationsBeforeHunt)
            {
                _isHuntMode = true;
                _huntReturnTimer = RollNextHuntInterval();
                HuntModeActivated?.Invoke();
            }
        }

        private void OnAgentVisitCompleted()
        {
            if (_isPermanentlyBurnedOut)
                return;

            if (_isHuntMode)
                _huntReturnTimer = RollNextHuntInterval();
            else
                _reconCooldownRemaining = _config != null ? _config.ReconVisitCooldownSeconds : 45f;
        }

        private void OnAgentBurnoutStarted()
        {
            if (_isPermanentlyBurnedOut)
                return;

            _isPermanentlyBurnedOut = true;
            PermanentlyBurnedOut?.Invoke();
        }

        private void OnAgentPermanentBurnoutCompleted()
        {
            _isPermanentlyBurnedOut = true;
        }

        private float RollNextHuntInterval()
        {
            if (_config == null)
                return 30f;

            float min = Mathf.Max(1f, _config.HuntReturnIntervalMin);
            float max = Mathf.Max(min, _config.HuntReturnIntervalMax);
            return UnityEngine.Random.Range(min, max);
        }

        private bool TryResolveSpawnTransform(bool behindPlayer, out Vector3 spawnPos, out Quaternion spawnRot)
        {
            ResolvePlayerIfNeeded();

            Transform playerTransform = _playerView != null && _playerView.PlayerTransform != null
                ? _playerView.PlayerTransform
                : (_playerView != null ? _playerView.transform : (_playerCamera != null ? _playerCamera.transform : null));

            if (playerTransform == null)
            {
                spawnPos = transform.position;
                spawnRot = transform.rotation;
                return !_useNavMeshPlacement;
            }

            Vector3 forward = _playerCamera != null ? _playerCamera.transform.forward : playerTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            else
                forward.Normalize();

            Vector3 baseDir = behindPlayer ? -forward : forward;

            // For Recon visits, prefer spawning directly at a nearby tactical cover corner behind/flanking the player
            // so Nemesis starts peeking from cover immediately rather than standing in open ground.
            if (behindPlayer && _config != null)
            {
                Vector3 playerEyePos = _playerCamera != null
                    ? _playerCamera.transform.position
                    : playerTransform.position + Vector3.up * 1.65f;

                if (NemesisCoverPeekSolver.TryFindCoverPeekSpot(
                    playerTransform.position + baseDir * _config.PreferredStalkDistance,
                    playerTransform.position,
                    forward,
                    playerEyePos,
                    _config,
                    _pooledAgent != null ? _pooledAgent.transform : null,
                    playerTransform,
                    _useNavMeshPlacement,
                    null,
                    out CoverPeekSpot coverSpot) &&
                    coverSpot.IsBehindCover)
                {
                    bool visibleInCam = _playerCamera != null &&
                        FlashbangUtility.IsPointInCameraView(_playerCamera, coverSpot.StandPosition + Vector3.up * 1.4f, _config.CoverMaxPlayerDistance + 2f);
                    if (!visibleInCam)
                    {
                        spawnPos = coverSpot.StandPosition;
                        spawnRot = LookRotationFlat(playerTransform.position - spawnPos);
                        return true;
                    }
                }
            }

            float minDist = behindPlayer ? _config.ReconSpawnMinDistance : _config.AmbushSpawnMinDistance;
            float maxDist = behindPlayer ? _config.ReconSpawnMaxDistance : _config.AmbushSpawnMaxDistance;
            float midDist = Mathf.Lerp(minDist, maxDist, 0.5f);

            float[] yawOffsets = { 0f, 22f, -22f, 45f, -45f, 70f, -70f };
            float[] distances = { midDist, maxDist, minDist };
            Vector3 playerEye = _playerCamera != null
                ? _playerCamera.transform.position
                : playerTransform.position + Vector3.up * 1.65f;
            Vector3 huntDestination = playerTransform.position;
            if (!behindPlayer && _useNavMeshPlacement)
            {
                if (!NavMesh.SamplePosition(huntDestination, out NavMeshHit playerHit, 2.5f, NavMesh.AllAreas))
                {
                    spawnPos = default;
                    spawnRot = Quaternion.identity;
                    return false;
                }

                huntDestination = playerHit.position;
                _huntPath ??= new NavMeshPath();
            }

            bool hasFallbackNavPos = false;
            Vector3 fallbackNavPos = Vector3.zero;

            for (int d = 0; d < distances.Length; d++)
            {
                for (int y = 0; y < yawOffsets.Length; y++)
                {
                    Vector3 dir = Quaternion.Euler(0f, yawOffsets[y], 0f) * baseDir;
                    Vector3 candidate = playerTransform.position + dir * distances[d];

                    if (!_useNavMeshPlacement)
                    {
                        spawnPos = candidate;
                        spawnRot = LookRotationFlat(playerTransform.position - spawnPos);
                        return true;
                    }

                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                        continue;

                    if (!behindPlayer && !NemesisCoverPeekSolver.HasCompletePath(hit.position, huntDestination, _huntPath))
                        continue;

                    if (behindPlayer && _playerCamera != null &&
                        FlashbangUtility.IsPointInCameraView(_playerCamera, hit.position + Vector3.up * 1.4f, maxDist + 4f))
                    {
                        continue;
                    }

                    if (!behindPlayer && _config != null)
                    {
                        if (!hasFallbackNavPos)
                        {
                            hasFallbackNavPos = true;
                            fallbackNavPos = hit.position;
                        }

                        // Prefer an unobstructed spot right in front of the player for Hunt Ambush
                        if (!NemesisCoverPeekSolver.HasClearWorldHeadSight(
                            hit.position + Vector3.up * 1.6f,
                            playerEye,
                            _config.ObstructionMask,
                            _pooledAgent != null ? _pooledAgent.transform : null,
                            playerTransform))
                        {
                            continue;
                        }
                    }

                    spawnPos = hit.position;
                    spawnRot = LookRotationFlat(playerTransform.position - spawnPos);
                    return true;
                }
            }

            if (hasFallbackNavPos)
            {
                spawnPos = fallbackNavPos;
                spawnRot = LookRotationFlat(playerTransform.position - spawnPos);
                return true;
            }

            spawnPos = playerTransform.position + baseDir * minDist;
            spawnRot = LookRotationFlat(playerTransform.position - spawnPos);
            return !_useNavMeshPlacement;
        }

        private static Quaternion LookRotationFlat(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return Quaternion.identity;

            return Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        private void ResolvePlayerIfNeeded()
        {
            if (_playerView == null)
                _playerView = FindFirstObjectByType<PlayerView>();

            if (_playerCamera == null && _playerView != null && _playerView.PlayerCamera != null)
                _playerCamera = _playerView.PlayerCamera.GetComponent<Camera>();
        }
    }
}
