using System;
using System.Collections.Generic;
using Failsafe.Enemies.Modular;
using Failsafe.Enemies.Nemesis;
using Failsafe.Enemies.Nemesis.States;
using Failsafe.GameSceneServices;
using Failsafe.Player;
using Failsafe.Player.View;
using Failsafe.PlayerMovements;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Enemies.Testing
{
    /// <summary>
    /// In-game QA Sandbox & AI Debug Menu for rapid verification of all standard enemies
    /// (Mastiff, Borzoi, Walker, Spider —) and Nemesis (CSM-9X).
    /// Hotkeys: F1 = Toggle Menu | F2 = World Labels | F3 = Free Cam | G = God Mode | T = Slow-Mo (0.35x)
    /// </summary>
    public sealed class EnemyTestSandboxController : MonoBehaviour
    {
        private enum MenuTab
        {
            Spawn,
            SelectedAi,
            Nemesis,
            World
        }

        [Header("Standard Enemy Prefabs")]
        [SerializeField] private GameObject _mastiffPrefab;
        [SerializeField] private GameObject _borzoiPrefab;
        [SerializeField] private GameObject _walkerPrefab;
        [SerializeField] private GameObject _spiderPrefab;

        [Header("Scene References")]
        [SerializeField] private NemesisDirector _nemesisDirector;
        [SerializeField] private NemesisTriggerZone _nemesisTriggerZone;
        [SerializeField] private Transform[] _patrolRoutePoints;
        [SerializeField] private Transform[] _arenaSpawnPoints;
        [SerializeField] private Transform _playerCenterSpawn;
        [SerializeField] private Transform _playerCorridorSpawn;
        [SerializeField] private Transform _playerBalconySpawn;

        [Header("Initial Defaults")]
        [SerializeField] private bool _startWithMenuOpen = true;
        [SerializeField] private bool _startWithGodMode = true;
        [SerializeField] private bool _showWorldLabels = true;

        private readonly List<Enemy> _spawnedEnemies = new List<Enemy>();
        private readonly List<string> _actionLog = new List<string>();

        private MenuTab _activeTab = MenuTab.Spawn;
        private bool _menuOpen;
        private bool _godMode;
        private bool _freeCamActive;
        private float _freeCamMoveSpeed = 10f;
        private float _freeCamYaw;
        private float _freeCamPitch;
        private GameObject _freeCamGo;
        private Camera _freeCam;
        private Enemy _selectedEnemy;
        private Vector2 _scrollPos;
        private float _savedTimeScale = 1f;
        private RunCheckpointData _savedNemesisSnapshot;

        // Cached scene services
        private PlayerView _playerView;
        private Camera _playerCamera;
        private PlayerControlBlocker _controlBlocker;
        private CursorLock _cursorLock;
        private IHealth _playerHealth;
        private GameSceneLifetimeScope _sceneScope;
        private CombatThreatRegistry _threatRegistry;
        private float _nextServiceResolveAt;

        // IMGUI styles
        private GUIStyle _boxStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _smallLabelStyle;
        private GUIStyle _worldTagStyle;
        private Texture2D _darkBgTex;
        private Texture2D _worldTagBgTex;

        private void Awake()
        {
            _godMode = _startWithGodMode;
        }

        private void Start()
        {
            ResolveSceneServices();
            ClampLegacyOverbrightQaLightIfNeeded();
            SetMenuOpen(_startWithMenuOpen);
            Log("Enemy QA Sandbox ready. F1=Menu | F2=Labels | F3=FreeCam | G=God | T=SlowMo.");
        }

        private static void ClampLegacyOverbrightQaLightIfNeeded()
        {
            // Safety fallback if the old QA scene is played before re-running Tools -> Build & Open Enemy QA Sandbox Scene.
            if (GameObject.Find("QA_GlobalVolume") != null || GameObject.Find("QA_GlobalVolume_AutoExp") != null)
                return;

            GameObject sunGo = GameObject.Find("QA_SunLight");
            if (sunGo != null && sunGo.TryGetComponent(out Light sun) && sun.intensity > 100f)
                sun.intensity = 6f;
        }

        private void OnDestroy()
        {
            SetFreeCamActive(false);
            SetMenuOpen(false);
            Time.timeScale = 1f;
            if (_freeCamGo != null) Destroy(_freeCamGo);
            if (_darkBgTex != null) Destroy(_darkBgTex);
            if (_worldTagBgTex != null) Destroy(_worldTagBgTex);
        }

        private void Update()
        {
            ResolveSceneServicesIfNeeded();
            PruneDeadDestroyedReferences();
            HandleHotkeys();
            UpdateFreeCamera();

            if (_godMode && _playerHealth != null && !_playerHealth.IsDead &&
                _playerHealth.CurrentHealth < _playerHealth.MaxHealth)
            {
                _playerHealth.AddHealth(_playerHealth.MaxHealth - _playerHealth.CurrentHealth);
            }

            // Keep cursor free while debug menu is open even if another UI touched it.
            if (_menuOpen && Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void HandleHotkeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.f1Key.wasPressedThisFrame)
                SetMenuOpen(!_menuOpen);

            if (kb.f2Key.wasPressedThisFrame)
            {
                _showWorldLabels = !_showWorldLabels;
                Log($"World labels: {(_showWorldLabels ? "ON" : "OFF")}");
            }

            if (kb.f3Key.wasPressedThisFrame)
                SetFreeCamActive(!_freeCamActive);

            if (kb.gKey.wasPressedThisFrame)
            {
                _godMode = !_godMode;
                Log($"Player God Mode: {(_godMode ? "ON" : "OFF")}");
            }

            if (kb.tKey.wasPressedThisFrame)
            {
                if (Mathf.Approximately(Time.timeScale, 1f))
                    SetTimeScale(0.35f);
                else
                    SetTimeScale(1f);
            }
        }

        private void SetMenuOpen(bool open)
        {
            _menuOpen = open;
            if (_controlBlocker != null)
            {
                if (open)
                {
                    _controlBlocker.AddLock(
                        PlayerControlLockIds.DebugMenu,
                        PlayerControlBlock.Look |
                        PlayerControlBlock.Shooting |
                        PlayerControlBlock.ItemUse |
                        PlayerControlBlock.Interaction);
                }
                else
                {
                    _controlBlocker.RemoveLock(PlayerControlLockIds.DebugMenu);
                }
            }

            if (_cursorLock != null)
            {
                _cursorLock.SetCursorLocked(!open);
            }
            else
            {
                Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = open;
            }
        }

        // --- IMGUI ---

        private void OnGUI()
        {
            EnsureStyles();

            if (_showWorldLabels)
                DrawWorldEnemyLabels();

            DrawTopStatusBar();

            if (!_menuOpen)
                return;

            float width = Mathf.Min(390f, Screen.width - 24f);
            float height = Mathf.Min(Screen.height - 62f, 780f);
            Rect panelRect = new Rect(Screen.width - width - 12f, 44f, width, height);

            GUI.Box(panelRect, GUIContent.none, _boxStyle);
            GUILayout.BeginArea(new Rect(panelRect.x + 8f, panelRect.y + 8f, panelRect.width - 16f, panelRect.height - 16f));

            DrawTabHeader();
            GUILayout.Space(6f);

            _scrollPos = GUILayout.BeginScrollView(_scrollPos, GUILayout.ExpandHeight(true));
            switch (_activeTab)
            {
                case MenuTab.Spawn:
                    DrawSpawnTab();
                    break;
                case MenuTab.SelectedAi:
                    DrawSelectedAiTab();
                    break;
                case MenuTab.Nemesis:
                    DrawNemesisTab();
                    break;
                case MenuTab.World:
                    DrawWorldTab();
                    break;
            }
            GUILayout.EndScrollView();

            DrawActionLogFooter();
            GUILayout.EndArea();
        }

        private void DrawTopStatusBar()
        {
            string nemesisStatus = "None";
            if (_nemesisDirector != null)
            {
                if (_nemesisDirector.IsPermanentlyBurnedOut)
                    nemesisStatus = "BURNED OUT";
                else if (_nemesisDirector.HasActiveEncounter && _nemesisDirector.ActiveAgent != null)
                    nemesisStatus = $"{(_nemesisDirector.IsHuntMode ? "HUNT" : "RECON")}:{ShortStateName(_nemesisDirector.ActiveAgent.CurrentState)}";
                else
                    nemesisStatus = $"{(_nemesisDirector.IsHuntMode ? "HUNT" : "RECON")} (Prov {_nemesisDirector.ProvocationCount}/{_nemesisDirector.Config?.ProvocationsBeforeHunt ?? 3})";
            }

            string barText =
                $"[F1] {(_menuOpen ? "Hide" : "Open")} Menu  |  [F3] FreeCam: {(_freeCamActive ? "ON" : "OFF")}  |  Enemies: {CountLivingEnemies()}  |  Nemesis: {nemesisStatus}  |  [G] God: {(_godMode ? "ON" : "OFF")}  |  [T] {Time.timeScale:0.00}x  |  [F2] Labels";

            float barWidth = Mathf.Min(Screen.width - 280f, 960f);
            barWidth = Mathf.Max(360f, barWidth);
            Rect barRect = new Rect(Screen.width - barWidth - 12f, 10f, barWidth, 28f);
            GUI.Box(barRect, GUIContent.none, _boxStyle);
            GUI.Label(new Rect(barRect.x + 8f, barRect.y + 4f, barRect.width - 16f, 22f), barText, _labelStyle);
        }

        private void DrawTabHeader()
        {
            GUILayout.BeginHorizontal();
            DrawTabButton("1. Spawn", MenuTab.Spawn);
            DrawTabButton("2. Selected AI", MenuTab.SelectedAi);
            DrawTabButton("3. Nemesis", MenuTab.Nemesis);
            DrawTabButton("4. World", MenuTab.World);
            GUILayout.EndHorizontal();
        }

        private void DrawTabButton(string label, MenuTab tab)
        {
            Color prev = GUI.backgroundColor;
            if (_activeTab == tab)
                GUI.backgroundColor = new Color(0.25f, 0.65f, 0.95f, 1f);

            if (GUILayout.Button(label, GUILayout.Height(26f)))
                _activeTab = tab;

            GUI.backgroundColor = prev;
        }

        private void DrawSpawnTab()
        {
            GUILayout.Label("Spawn Standard Enemies (in front of player)", _headerStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Mastiff", GUILayout.Height(28f)))
                SpawnEnemy(_mastiffPrefab, "Mastiff");
            if (GUILayout.Button("+ Borzoi", GUILayout.Height(28f)))
                SpawnEnemy(_borzoiPrefab, "Borzoi");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Walker", GUILayout.Height(28f)))
                SpawnEnemy(_walkerPrefab, "Walker");
            if (GUILayout.Button("+ Spider", GUILayout.Height(28f)))
                SpawnEnemy(_spiderPrefab, "Spider");
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Spawn All 4 on Arena", GUILayout.Height(26f)))
                SpawnAllFourOnArena();
            if (GUILayout.Button("Clear All Enemies", GUILayout.Height(26f)))
                ClearAllStandardEnemies();
            GUILayout.EndHorizontal();

            GUILayout.Space(10f);
            GUILayout.Label($"Active Scene Enemies ({_spawnedEnemies.Count})", _headerStyle);

            if (GUILayout.Button("Select Nearest Enemy to Crosshair"))
                SelectNearestEnemy();

            List<Enemy> allEnemies = CollectAllSceneEnemies();
            if (allEnemies.Count == 0)
            {
                GUILayout.Label("No standard enemies active. Use buttons above to spawn.", _smallLabelStyle);
                return;
            }

            for (int i = 0; i < allEnemies.Count; i++)
            {
                Enemy enemy = allEnemies[i];
                if (enemy == null)
                    continue;

                bool isSelected = ReferenceEquals(enemy, _selectedEnemy);
                string hpStr = enemy.Health != null ? $"{enemy.Health.CurrentHealth:0}/{enemy.Health.MaxHealth:0}" : "?";
                string senses = $"{(enemy.DebugCanSeePlayer ? "EYE" : "---")}/{(enemy.DebugCanHearPlayer ? "EAR" : "---")}";
                string rowText = $"{(isSelected ? "> " : "")}{enemy.name} | {ShortStateName(enemy.CurrentState)} | A:{enemy.DebugAlertness:0} | HP:{hpStr} | {senses}";

                Color rowPrev = GUI.backgroundColor;
                if (isSelected)
                    GUI.backgroundColor = new Color(0.25f, 0.55f, 0.85f);

                if (GUILayout.Button(rowText, GUILayout.Height(24f)))
                {
                    _selectedEnemy = enemy;
                    _activeTab = MenuTab.SelectedAi;
                }

                GUI.backgroundColor = rowPrev;
            }
        }

        private void DrawSelectedAiTab()
        {
            if (_selectedEnemy == null)
            {
                SelectNearestEnemy();
                if (_selectedEnemy == null)
                {
                    GUILayout.Label("No enemy selected. Spawn one in Tab 1.", _labelStyle);
                    return;
                }
            }

            Enemy e = _selectedEnemy;
            GUILayout.Label($"Target: {e.name}", _headerStyle);

            float dist = _playerView != null ? Vector3.Distance(GetPlayerPosition(), e.transform.position) : 0f;
            string hpStr = e.Health != null ? $"{e.Health.CurrentHealth:0.0} / {e.Health.MaxHealth:0.0} (Dead={e.Health.IsDead})" : "n/a";
            GUILayout.Label($"State: {ShortStateName(e.CurrentState)}   |   Engaged: {e.IsEngagedWithPlayer}", _labelStyle);
            GUILayout.Label($"HP: {hpStr}   |   Dist: {dist:0.1}m", _smallLabelStyle);
            GUILayout.Label($"Alertness: {e.DebugAlertness:0.0}%   |   See: {e.DebugCanSeePlayer}   |   Hear: {e.DebugCanHearPlayer}", _smallLabelStyle);

            GUILayout.Space(6f);
            GUILayout.Label("Awareness & Noise Stimuli", _headerStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Calm (0%)"))
            {
                e.DebugAwarenessMeter?.DebugSetAlertness(0f);
                Log($"{e.name}: Alertness -> 0%");
            }
            if (GUILayout.Button("Check (45%)"))
            {
                e.DebugAwarenessMeter?.DebugSetAlertness(45f);
                Log($"{e.name}: Alertness -> 45%");
            }
            if (GUILayout.Button("Chase (100%)"))
            {
                e.DebugAwarenessMeter?.DebugSetAlertness(100f);
                Log($"{e.name}: Alertness -> 100%");
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Noise at Player"))
                EmitNoise(GetPlayerPosition(), 16f);
            if (GUILayout.Button("Noise at Crosshair"))
                EmitNoiseAtCrosshair(16f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Silent Intel -> Selected (Player Pos)"))
            {
                Vector3 playerPos = GetPlayerPosition();
                bool ok = EnemyIntelRelay.DispatchToSpecific(e, playerPos, this);
                Log(ok
                    ? $"{e.name}: Received silent intel at {playerPos:F1} (Alertness={e.DebugAlertness:0}%)"
                    : $"{e.name}: Busy/Disabled or AcceptIntelOrders=false (ignored intel).");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Effects & Damage (Instant Test)", _headerStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("EMP (4s)"))
            {
                e.OnEmpHit(-e.transform.forward, 4f);
                Log($"{e.name}: EMP hit (4s)");
            }
            if (GUILayout.Button("Stasis (4s)"))
            {
                TriggerStasisOnGameObject(e.gameObject, 4f);
                Log($"{e.name}: Stasis (4s)");
            }
            if (GUILayout.Button("WeakPoint Stun"))
            {
                e.TriggerWeakPointStun(2.5f, 40f);
                Log($"{e.name}: WeakPoint stun (2.5s, -40% speed)");
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dmg -25"))
                DamageEnemy(e, 25f);
            if (GUILayout.Button("Heal Full"))
            {
                if (e.Health != null && !e.Health.IsDead)
                    e.Health.AddHealth(e.Health.MaxHealth - e.Health.CurrentHealth);
                Log($"{e.name}: Healed to full");
            }
            if (GUILayout.Button("Kill"))
            {
                e.DeathState();
                Log($"{e.name}: Forced DeathState");
            }
            if (GUILayout.Button("Remove"))
            {
                _spawnedEnemies.Remove(e);
                Destroy(e.gameObject);
                _selectedEnemy = null;
                Log("Removed selected enemy");
                return;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Force Any Registered FSM State (1-Click)", _headerStyle);
            BehaviorStateMachine fsm = e.DebugStateMachine;
            if (fsm != null)
            {
                DrawStateForceButtons(fsm, e.name);
            }
        }

        private void DrawNemesisTab()
        {
            if (_nemesisDirector == null)
                _nemesisDirector = FindFirstObjectByType<NemesisDirector>();

            if (_nemesisDirector == null)
            {
                GUILayout.Label("No NemesisDirector found in scene.", _labelStyle);
                return;
            }

            NemesisDirector dir = _nemesisDirector;
            NemesisAgent agent = dir.ActiveAgent;
            NemesisConfig cfg = dir.Config;

            GUILayout.Label("Nemesis (CSM-9X) Director Telemetry", _headerStyle);
            string phase = dir.IsPermanentlyBurnedOut ? "PERMANENTLY BURNED OUT" : (dir.IsHuntMode ? "HUNT MODE" : "RECON MODE");
            GUILayout.Label($"Phase: {phase}  |  Provocations: {dir.ProvocationCount} / {cfg?.ProvocationsBeforeHunt ?? 3}", _labelStyle);
            GUILayout.Label($"Grace: {dir.GraceElapsedSeconds:0.0}s / {cfg?.InitialLockoutSeconds ?? 300f:0}s  |  Hunt Return: {dir.HuntReturnTimer:0.0}s", _smallLabelStyle);

            string blockReason = null;
            bool saveBlocked = _threatRegistry != null && _threatRegistry.HasActiveThreat(out blockReason);
            GUILayout.Label($"Checkpoint Save Blocked: {(saveBlocked ? "YES (" + blockReason + ")" : "NO")}", _smallLabelStyle);

            if (agent != null && agent.IsVisitActive)
            {
                GUILayout.Space(4f);
                GUILayout.Label($"Active State: {ShortStateName(agent.CurrentState)}", _headerStyle);
                float cloak = agent.Cloak != null ? agent.Cloak.CloakAmount : 0f;
                bool emp = agent.Cloak != null && agent.Cloak.IsCloakSuppressedByEmp;
                string gazeInfo = agent.Gaze != null
                    ? $"Notice={agent.Gaze.NoticeHoldSeconds:0.00}s/{cfg?.GazeNoticeConfirmSeconds ?? 0.55f:0.0}s Stare={agent.Gaze.IsPlayerStaring} Close={agent.Gaze.IsPlayerInCloseProximity} Focus={agent.Gaze.SustainedGazeSeconds:0.00}s/{cfg?.GazeSecondsBeforeFlashCharge ?? 1.6f:0.0}s Dist={agent.Gaze.DistanceToPlayer:0.1}m"
                    : "n/a";
                GUILayout.Label($"Cloak: {cloak:0.00} | EMP: {emp} | HuntLeft: {agent.HuntRemainingSeconds:0.1}s", _smallLabelStyle);
                GUILayout.Label($"Gaze: {gazeInfo}", _smallLabelStyle);
                if (agent.CurrentState is NemesisStalkState stalk)
                {
                    string leanLabel = stalk.ActivePeekLeanSide < -0.1f ? "LEFT" : (stalk.ActivePeekLeanSide > 0.1f ? "RIGHT" : "CENTER");
                    GUILayout.Label($"Stalk: {stalk.SubMode} | Cover={stalk.IsPeekingFromCover} | Lean={leanLabel} | HeadLoS={stalk.HasClearHeadSight} | IntelPings={stalk.IntelPingsEmitted} (Last={stalk.LastIntelRecipientsCount})", _smallLabelStyle);
                }
            }
            else
            {
                GUILayout.Label("Active Visit: Pooled / Waiting", _smallLabelStyle);
            }

            GUILayout.Space(8f);
            GUILayout.Label("1-Click Encounters & Counterplay", _headerStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(dir.IsHuntMode ? "Next Visit (HUNT Front)" : "Next Visit (Recon Behind)", GUILayout.Height(28f)))
            {
                bool ok = dir.ForceNextEncounter();
                Log(ok
                    ? (dir.IsHuntMode ? "Nemesis: Hunt Ambush spawned in front!" : "Nemesis: Recon spawned behind player!")
                    : "Nemesis: Failed to spawn encounter (check NavMesh / Burnout).");
            }
            if (GUILayout.Button("Force Hunt (Front)", GUILayout.Height(28f)))
            {
                bool ok = dir.ForceStartHuntAmbush();
                Log(ok ? "Nemesis: Hunt Ambush spawned in front!" : "Nemesis: Failed to spawn Hunt (check NavMesh / Burnout).");
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Ping Trigger Zone"))
            {
                bool ok = _nemesisTriggerZone != null
                    ? _nemesisTriggerZone.TriggerNemesisInterest()
                    : dir.TryTriggerReconFromZone(GetPlayerPosition());
                Log(ok ? "TriggerZone spawned Recon visit." : "TriggerZone ignored (lockout / cooldown / hunt / active).");
            }
            if (GUILayout.Button("Skip 5m Lockout"))
            {
                if (cfg != null)
                    dir.Tick(Mathf.Max(0f, cfg.InitialLockoutSeconds - dir.GraceElapsedSeconds + 1f));
                Log("Nemesis: Lockout fast-forwarded.");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("EMP Hit (5s)"))
            {
                if (agent != null && agent.IsVisitActive)
                {
                    agent.OnEmpHit(Vector3.forward, 5f);
                    Log("Nemesis: EMP hit applied (cloak suppressed, flash charge aborted).");
                }
                else Log("Nemesis is not active.");
            }
            if (GUILayout.Button("Stasis (4s)"))
            {
                if (agent != null && agent.IsVisitActive)
                {
                    TriggerStasisOnGameObject(agent.gameObject, 4f);
                    Log("Nemesis: Stasis applied (4s).");
                }
                else Log("Nemesis is not active.");
            }
            if (GUILayout.Button("Normal Bullet"))
            {
                if (agent != null && agent.IsVisitActive)
                {
                    agent.TakeDamage(new DamageInfo(50f, DamageType.Physical, DamageApplicationKind.Contact));
                    Log("Nemesis: Absorbed normal weapon hit (no HP loss).");
                }
                else Log("Nemesis is not active.");
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.9f, 0.35f, 0.25f);
            if (GUILayout.Button("Flashbang Burnout!", GUILayout.Height(26f)))
            {
                Vector3 origin = agent != null && agent.IsVisitActive ? agent.transform.position + Vector3.up : GetPlayerPosition();
                int hit = FlashbangUtility.NotifyFlashTargets(origin, 14f, 3f);
                Log($"Detonated Flashbang at Nemesis (IFlashbangTarget hits={hit}).");
            }
            GUI.backgroundColor = prev;

            if (GUILayout.Button("Reset Run State", GUILayout.Height(26f)))
            {
                dir.ResetRunState();
                Log("Nemesis: Run state fully reset.");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Capture Save Snapshot"))
            {
                _savedNemesisSnapshot = new RunCheckpointData();
                dir.Capture(_savedNemesisSnapshot);
                Log($"Captured snapshot: Prov={_savedNemesisSnapshot.nemesis.provocationCount}, Hunt={_savedNemesisSnapshot.nemesis.isHuntMode}, Burned={_savedNemesisSnapshot.nemesis.isPermanentlyBurnedOut}");
            }
            if (GUILayout.Button("Restore Snapshot"))
            {
                if (_savedNemesisSnapshot != null)
                {
                    dir.RestoreAsync(_savedNemesisSnapshot, null);
                    Log("Restored Nemesis state from snapshot.");
                }
                else Log("No snapshot captured yet.");
            }
            GUILayout.EndHorizontal();

            if (cfg != null)
            {
                GUILayout.Space(8f);
                GUILayout.Label("Live Runtime Config Tweaks", _headerStyle);
                cfg.EnableIntelBeacon = GUILayout.Toggle(cfg.EnableIntelBeacon, " Enable Intel Beacon (pings enemies when ignored)");
                cfg.AbortFlashChargeOnLookAway = GUILayout.Toggle(cfg.AbortFlashChargeOnLookAway, " Abort Flash Charge if player looks away");
            }

            if (agent != null && agent.IsVisitActive && agent.StateMachine != null)
            {
                GUILayout.Space(8f);
                GUILayout.Label("Force Nemesis FSM State (1-Click)", _headerStyle);
                DrawStateForceButtons(agent.StateMachine, "Nemesis");
            }
        }

        private void DrawWorldTab()
        {
            GUILayout.Label("Player QA Helpers", _headerStyle);
            _godMode = GUILayout.Toggle(_godMode, " God Mode (Auto-Heal Player) [G]");
            _showWorldLabels = GUILayout.Toggle(_showWorldLabels, " Floating 3D Enemy Labels [F2]");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Full Heal Player"))
            {
                if (_playerHealth != null && !_playerHealth.IsDead)
                    _playerHealth.AddHealth(_playerHealth.MaxHealth - _playerHealth.CurrentHealth);
                Log("Player healed to 100%.");
            }
            if (GUILayout.Button("Flashbang at Crosshair"))
            {
                Vector3 targetPos = GetCrosshairWorldPoint(12f);
                int targets = FlashbangUtility.NotifyFlashTargets(targetPos, 12f, 2.8f);
                FlashbangUtility.TryFlashPlayerCamera(targetPos, 12f, 2.5f);
                Log($"Detonated flashbang at crosshair (targets hit={targets}).");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Universal Silent Intel Relay (No Alarm Until Seen)", _headerStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dispatch Intel Ping (Nearest)", GUILayout.Height(26f)))
            {
                Vector3 pos = GetPlayerPosition();
                int count = EnemyIntelRelay.DispatchPlayerPosition(pos, 45f, 1, requireNavMeshPath: true, source: this);
                Log(count > 0
                    ? $"Intel Relay: Sent player pos {pos:F1} to {count} nearest robot (silent, no alarm)."
                    : "Intel Relay: No free reachable robot found within 45m.");
            }
            if (GUILayout.Button("Intel Ping at Crosshair", GUILayout.Height(26f)))
            {
                Vector3 pos = GetCrosshairWorldPoint(18f);
                int count = EnemyIntelRelay.DispatchPlayerPosition(pos, 45f, 1, requireNavMeshPath: true, source: this);
                Log(count > 0
                    ? $"Intel Relay: Sent crosshair pos {pos:F1} to {count} nearest robot (silent, no alarm)."
                    : "Intel Relay: No free reachable robot found within 45m.");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Quick Player Teleports", _headerStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Arena Entrance"))
                TeleportPlayer(_playerCenterSpawn, new Vector3(0f, 1.1f, -18f));
            if (GUILayout.Button("Ambush Corridor"))
                TeleportPlayer(_playerCorridorSpawn, new Vector3(20f, 1.1f, -10f));
            if (GUILayout.Button("Balcony (Top View)"))
                TeleportPlayer(_playerBalconySpawn, new Vector3(-20f, 3.6f, -14f));
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Free Observer Camera [F3] (Player stays frozen as bait!)", _headerStyle);
            GUILayout.Label("WASD = Fly | E/Q = Up/Down | Shift = Fast | Scroll = Speed | RMB/Mouse = Look", _smallLabelStyle);
            GUILayout.BeginHorizontal();
            Color camPrev = GUI.backgroundColor;
            if (_freeCamActive)
                GUI.backgroundColor = new Color(0.25f, 0.72f, 0.35f);
            if (GUILayout.Button(_freeCamActive ? "Exit Free Cam [F3]" : "Enter Free Cam [F3]", GUILayout.Height(26f)))
                SetFreeCamActive(!_freeCamActive);
            GUI.backgroundColor = camPrev;

            if (GUILayout.Button("Snap to Nemesis", GUILayout.Height(26f)))
                SnapFreeCamToNemesis();
            if (GUILayout.Button("Reset to Player", GUILayout.Height(26f)))
                ResetFreeCamToPlayer();
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label($"Time Scale ({Time.timeScale:0.00}x) [T = Slow-Mo]", _headerStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("0x")) SetTimeScale(0f);
            if (GUILayout.Button("0.25x")) SetTimeScale(0.25f);
            if (GUILayout.Button("0.5x")) SetTimeScale(0.5f);
            if (GUILayout.Button("1.0x")) SetTimeScale(1f);
            if (GUILayout.Button("2.0x")) SetTimeScale(2f);
            GUILayout.EndHorizontal();
        }

        private void DrawStateForceButtons(BehaviorStateMachine fsm, string label)
        {
            var uniqueStates = new List<BehaviorState>();
            if (fsm.States != null)
            {
                for (int i = 0; i < fsm.States.Count; i++)
                {
                    if (fsm.States[i] != null && !uniqueStates.Contains(fsm.States[i]))
                        uniqueStates.Add(fsm.States[i]);
                }
            }

            if (fsm.ForcedStates != null)
            {
                for (int i = 0; i < fsm.ForcedStates.Count; i++)
                {
                    if (fsm.ForcedStates[i] != null && !uniqueStates.Contains(fsm.ForcedStates[i]))
                        uniqueStates.Add(fsm.ForcedStates[i]);
                }
            }

            int columns = 2;
            for (int i = 0; i < uniqueStates.Count; i += columns)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < columns && i + c < uniqueStates.Count; c++)
                {
                    BehaviorState st = uniqueStates[i + c];
                    bool isCurrent = ReferenceEquals(st, fsm.CurrentState);
                    Color prev = GUI.backgroundColor;
                    if (isCurrent)
                        GUI.backgroundColor = new Color(0.25f, 0.72f, 0.35f);

                    if (GUILayout.Button(ShortStateName(st), GUILayout.Height(23f)))
                    {
                        float? dur = st is BehaviorForcedState && !st.IsTerminal ? 4f : (float?)null;
                        fsm.TryDebugForceState(st, dur);
                        Log($"{label}: Forced -> {ShortStateName(st)}");
                    }

                    GUI.backgroundColor = prev;
                }
                GUILayout.EndHorizontal();
            }
        }

        private void DrawActionLogFooter()
        {
            GUILayout.Space(6f);
            GUILayout.Label("Recent QA Log", _headerStyle);
            for (int i = 0; i < _actionLog.Count; i++)
                GUILayout.Label(_actionLog[i], _smallLabelStyle);
        }

        private void DrawWorldEnemyLabels()
        {
            Camera cam = (_freeCamActive && _freeCam != null)
                ? _freeCam
                : (_playerCamera != null ? _playerCamera : Camera.main);
            if (cam == null)
                return;

            List<Enemy> enemies = CollectAllSceneEnemies();
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy e = enemies[i];
                if (e == null || !e.gameObject.activeInHierarchy)
                    continue;

                Vector3 worldPos = e.transform.position + Vector3.up * 2.4f;
                string hp = e.Health != null ? $"{e.Health.CurrentHealth:0}/{e.Health.MaxHealth:0}" : "?";
                string text = $"{e.name}\n{ShortStateName(e.CurrentState)} | A:{e.DebugAlertness:0}% | HP:{hp}";
                DrawScreenTag(cam, worldPos, text, ReferenceEquals(e, _selectedEnemy) ? Color.cyan : Color.white);
            }

            if (_nemesisDirector != null && _nemesisDirector.ActiveAgent != null && _nemesisDirector.ActiveAgent.IsVisitActive)
            {
                NemesisAgent n = _nemesisDirector.ActiveAgent;
                float cloak = n.Cloak != null ? n.Cloak.CloakAmount : 0f;
                float gaze = n.Gaze != null ? n.Gaze.SustainedGazeSeconds : 0f;
                string text = $"NEMESIS ({(_nemesisDirector.IsHuntMode ? "HUNT" : "RECON")})\n{ShortStateName(n.CurrentState)} | Cloak:{cloak:0.0} | Gaze:{gaze:0.1}s";
                DrawScreenTag(cam, n.transform.position + Vector3.up * 2.65f, text, new Color(1f, 0.45f, 0.35f));
            }
        }

        private void DrawScreenTag(Camera cam, Vector3 worldPos, string text, Color textColor)
        {
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0.1f || screenPos.z > 45f)
                return;

            float guiY = Screen.height - screenPos.y;
            GUIContent content = new GUIContent(text);
            Vector2 size = _worldTagStyle.CalcSize(content);
            size.x += 10f;
            size.y += 6f;

            Rect rect = new Rect(screenPos.x - size.x * 0.5f, guiY - size.y, size.x, size.y);
            Color prev = GUI.contentColor;
            GUI.contentColor = textColor;
            GUI.Box(rect, content, _worldTagStyle);
            GUI.contentColor = prev;
        }

        // --- Gameplay Actions ---

        private Enemy SpawnEnemy(GameObject prefab, string label, Vector3? explicitPos = null)
        {
            if (prefab == null)
            {
                Log($"Prefab missing for {label}!");
                return null;
            }

            Vector3 targetPos = explicitPos ?? GetSpawnPositionInFrontOfPlayer(11f);
            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                targetPos = hit.position;

            Quaternion rot = LookAtFlat(GetPlayerPosition() - targetPos);

            GameObject instance = _sceneScope != null && _sceneScope.Container != null
                ? _sceneScope.Container.Instantiate(prefab, targetPos, rot)
                : Instantiate(prefab, targetPos, rot);

            instance.name = $"{label}_{_spawnedEnemies.Count + 1}";

            Enemy enemy = instance.GetComponent<Enemy>();
            if (enemy != null)
            {
                if (_patrolRoutePoints != null && _patrolRoutePoints.Length > 0)
                    enemy.SetManualPatrolPoints(_patrolRoutePoints);

                _spawnedEnemies.Add(enemy);
                _selectedEnemy = enemy;
            }

            Log($"Spawned {instance.name}");
            return enemy;
        }

        private void SpawnAllFourOnArena()
        {
            GameObject[] prefabs = { _mastiffPrefab, _borzoiPrefab, _walkerPrefab, _spiderPrefab };
            string[] names = { "Mastiff", "Borzoi", "Walker", "Spider" };
            Vector3[] fallbackOffsets =
            {
                new Vector3(-7f, 0f, 4f),
                new Vector3(7f, 0f, 6f),
                new Vector3(-4f, 0f, 12f),
                new Vector3(5f, 0f, 13f)
            };

            for (int i = 0; i < prefabs.Length; i++)
            {
                Vector3 pos = _arenaSpawnPoints != null && i < _arenaSpawnPoints.Length && _arenaSpawnPoints[i] != null
                    ? _arenaSpawnPoints[i].position
                    : fallbackOffsets[i];
                SpawnEnemy(prefabs[i], names[i], pos);
            }
        }

        private void ClearAllStandardEnemies()
        {
            List<Enemy> all = CollectAllSceneEnemies();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null)
                    Destroy(all[i].gameObject);
            }

            _spawnedEnemies.Clear();
            _selectedEnemy = null;
            Log($"Cleared {all.Count} standard enemies.");
        }

        private void SelectNearestEnemy()
        {
            List<Enemy> all = CollectAllSceneEnemies();
            if (all.Count == 0)
            {
                _selectedEnemy = null;
                return;
            }

            Camera viewCam = GetActiveViewCamera();
            Vector3 origin = viewCam != null ? viewCam.transform.position : GetPlayerPosition();
            Vector3 forward = viewCam != null ? viewCam.transform.forward : Vector3.forward;

            Enemy best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < all.Count; i++)
            {
                Enemy e = all[i];
                if (e == null || !e.gameObject.activeInHierarchy)
                    continue;

                Vector3 toEnemy = e.transform.position + Vector3.up - origin;
                float dist = toEnemy.magnitude;
                float anglePenalty = Vector3.Angle(forward, toEnemy) * 0.25f;
                float score = dist + anglePenalty;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = e;
                }
            }

            _selectedEnemy = best;
            if (best != null)
                Log($"Selected: {best.name}");
        }

        private void EmitNoise(Vector3 position, float strength)
        {
            if (SignalManager.Instance != null && SignalManager.Instance.PlayerNoiseChanel != null)
            {
                SignalManager.Instance.PlayerNoiseChanel.Add(position, strength, 3f);
                Log($"Emitted noise (str={strength:0}) at {position:F1}");
            }
            else
            {
                Log("SignalManager.Instance not found!");
            }
        }

        private void EmitNoiseAtCrosshair(float strength)
        {
            EmitNoise(GetCrosshairWorldPoint(18f), strength);
        }

        private void TriggerStasisOnGameObject(GameObject target, float duration)
        {
            if (target == null)
                return;

            Stasisable stasis = target.GetComponent<Stasisable>() ?? target.GetComponentInChildren<Stasisable>(true);
            if (stasis != null)
                stasis.StasisHit(duration, defaultMode: true);
            else if (target.TryGetComponent(out Failsafe.Scripts.EffectSystem.Targets.IDisableableAgent disableable))
                disableable.DisableAgent(duration);
        }

        private void DamageEnemy(Enemy enemy, float amount)
        {
            if (enemy == null)
                return;

            if (enemy.TryGetComponent(out IDamageable damageable))
            {
                damageable.TakeDamage(new DamageInfo(amount, DamageType.Physical, DamageApplicationKind.Contact));
                Log($"{enemy.name}: Applied {amount:0} physical damage.");
            }
            else if (enemy.Health != null)
            {
                enemy.Health.AddHealth(-amount);
                Log($"{enemy.name}: Reduced health by {amount:0}.");
            }
        }

        private void TeleportPlayer(Transform target, Vector3 fallbackPos)
        {
            if (_playerView == null)
                return;

            Transform playerTransform = _playerView.PlayerTransform != null ? _playerView.PlayerTransform : _playerView.transform;
            CharacterController cc = _playerView.CharacterController ?? playerTransform.GetComponent<CharacterController>();
            Vector3 pos = target != null ? target.position : fallbackPos;

            if (cc != null) cc.enabled = false;
            playerTransform.position = pos;
            if (target != null)
                playerTransform.rotation = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
            if (cc != null) cc.enabled = true;

            Log($"Teleported player to {pos:F1}");
        }

        private void SetTimeScale(float scale)
        {
            _savedTimeScale = Mathf.Clamp(scale, 0f, 3f);
            Time.timeScale = _savedTimeScale;
            Log($"TimeScale = {Time.timeScale:0.00}x");
        }

        // --- Independent Free Observer Camera (keeps Player & PlayerCamera untouched for authentic AI/Gaze testing) ---

        private void SetFreeCamActive(bool active)
        {
            if (_freeCamActive == active)
                return;

            ResolveSceneServices();
            _freeCamActive = active;

            if (active)
            {
                EnsureFreeCameraCreated();
                ResetFreeCamToPlayer();

                if (_playerCamera != null)
                    _playerCamera.enabled = false;
                if (_freeCam != null)
                    _freeCam.enabled = true;

                _controlBlocker?.AddLock(PlayerControlLockIds.FreeCamera, PlayerControlBlock.All);
                Log("Free Cam ON (Player frozen in place; Nemesis gaze still tracks Player's real eyes).");
            }
            else
            {
                if (_freeCam != null)
                    _freeCam.enabled = false;
                if (_playerCamera != null)
                    _playerCamera.enabled = true;

                _controlBlocker?.RemoveLock(PlayerControlLockIds.FreeCamera);
                Log("Free Cam OFF (returned to Player POV).");
            }
        }

        private void EnsureFreeCameraCreated()
        {
            if (_freeCamGo != null && _freeCam != null)
                return;

            _freeCamGo = new GameObject("QA_FreeObserverCamera");
            _freeCam = _freeCamGo.AddComponent<Camera>();
            HDAdditionalCameraData freeHd = _freeCamGo.AddComponent<HDAdditionalCameraData>();

            if (_playerCamera != null)
            {
                _freeCam.fieldOfView = _playerCamera.fieldOfView;
                _freeCam.nearClipPlane = _playerCamera.nearClipPlane;
                _freeCam.farClipPlane = _playerCamera.farClipPlane;
                _freeCam.cullingMask = _playerCamera.cullingMask;
                _freeCam.depth = _playerCamera.depth + 20f;

                if (_playerCamera.TryGetComponent(out HDAdditionalCameraData playerHd))
                {
                    freeHd.volumeLayerMask = playerHd.volumeLayerMask;
                    freeHd.antialiasing = playerHd.antialiasing;
                }
            }
            else
            {
                _freeCam.fieldOfView = 70f;
                _freeCam.farClipPlane = 500f;
                _freeCam.depth = 50f;
            }

            _freeCam.enabled = false;
        }

        private void ResetFreeCamToPlayer()
        {
            if (_freeCamGo == null)
                return;

            Transform src = _playerCamera != null ? _playerCamera.transform : (_playerView != null ? _playerView.transform : transform);
            Vector3 startPos = src.position - src.forward * 2.5f + Vector3.up * 1.2f;
            _freeCamGo.transform.position = startPos;
            Vector3 euler = src.eulerAngles;
            _freeCamYaw = euler.y;
            _freeCamPitch = NormalizePitch(euler.x);
            _freeCamGo.transform.rotation = Quaternion.Euler(_freeCamPitch, _freeCamYaw, 0f);
        }

        private void SnapFreeCamToNemesis()
        {
            if (_nemesisDirector == null || _nemesisDirector.ActiveAgent == null || !_nemesisDirector.ActiveAgent.IsVisitActive)
            {
                Log("Nemesis is not currently active.");
                return;
            }

            if (!_freeCamActive)
                SetFreeCamActive(true);

            Transform nem = _nemesisDirector.ActiveAgent.transform;
            Vector3 targetCenter = nem.position + Vector3.up * 1.4f;
            Vector3 camPos = targetCenter + (nem.right * 2.8f + nem.forward * 2.6f + Vector3.up * 1.0f);
            _freeCamGo.transform.position = camPos;
            Vector3 lookDir = (targetCenter - camPos).normalized;
            Quaternion lookRot = Quaternion.LookRotation(lookDir, Vector3.up);
            _freeCamYaw = lookRot.eulerAngles.y;
            _freeCamPitch = NormalizePitch(lookRot.eulerAngles.x);
            _freeCamGo.transform.rotation = Quaternion.Euler(_freeCamPitch, _freeCamYaw, 0f);
            Log("Free Cam snapped to Nemesis.");
        }

        private void UpdateFreeCamera()
        {
            if (!_freeCamActive || _freeCamGo == null)
                return;

            float dt = Time.unscaledDeltaTime;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            // Mouse look: always active when F1 menu is hidden; hold RMB when menu is open so you can still click UI buttons.
            bool canLook = mouse != null && (!_menuOpen || mouse.rightButton.isPressed);
            if (canLook)
            {
                Vector2 delta = mouse.delta.ReadValue();
                const float sensitivity = 0.14f;
                _freeCamYaw += delta.x * sensitivity;
                _freeCamPitch = Mathf.Clamp(_freeCamPitch - delta.y * sensitivity, -88f, 88f);
                _freeCamGo.transform.rotation = Quaternion.Euler(_freeCamPitch, _freeCamYaw, 0f);
            }

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    _freeCamMoveSpeed = Mathf.Clamp(_freeCamMoveSpeed + Mathf.Sign(scroll) * 1.5f, 2f, 35f);
            }

            if (kb != null)
            {
                Vector3 move = Vector3.zero;
                Transform t = _freeCamGo.transform;
                if (kb.wKey.isPressed) move += t.forward;
                if (kb.sKey.isPressed) move -= t.forward;
                if (kb.dKey.isPressed) move += t.right;
                if (kb.aKey.isPressed) move -= t.right;
                if (kb.eKey.isPressed || kb.spaceKey.isPressed) move += Vector3.up;
                if (kb.qKey.isPressed || kb.leftCtrlKey.isPressed) move -= Vector3.up;

                if (move.sqrMagnitude > 0.001f)
                {
                    float speed = _freeCamMoveSpeed * (kb.leftShiftKey.isPressed ? 2.5f : 1f);
                    t.position += move.normalized * (speed * dt);
                }
            }
        }

        private static float NormalizePitch(float eulerX)
        {
            return eulerX > 180f ? eulerX - 360f : eulerX;
        }

        // --- Helpers ---

        private List<Enemy> CollectAllSceneEnemies()
        {
            Enemy[] found = FindObjectsByType<Enemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var list = new List<Enemy>(found.Length);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null)
                    list.Add(found[i]);
            }
            return list;
        }

        private int CountLivingEnemies()
        {
            List<Enemy> all = CollectAllSceneEnemies();
            int alive = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && (all[i].Health == null || !all[i].Health.IsDead))
                    alive++;
            }
            return alive;
        }

        private void PruneDeadDestroyedReferences()
        {
            for (int i = _spawnedEnemies.Count - 1; i >= 0; i--)
            {
                if (_spawnedEnemies[i] == null)
                    _spawnedEnemies.RemoveAt(i);
            }

            if (_selectedEnemy == null && _spawnedEnemies.Count > 0)
                _selectedEnemy = _spawnedEnemies[_spawnedEnemies.Count - 1];
        }

        private Vector3 GetPlayerPosition()
        {
            if (_playerView != null && _playerView.PlayerTransform != null)
                return _playerView.PlayerTransform.position;
            if (_playerView != null)
                return _playerView.transform.position;
            if (_playerCamera != null)
                return _playerCamera.transform.position;
            return Vector3.zero;
        }

        private Vector3 GetSpawnPositionInFrontOfPlayer(float distance)
        {
            Vector3 origin = GetPlayerPosition();
            Vector3 forward = _playerCamera != null ? _playerCamera.transform.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            else
                forward.Normalize();

            return origin + forward * distance;
        }

        private Camera GetActiveViewCamera()
        {
            if (_freeCamActive && _freeCam != null)
                return _freeCam;
            return _playerCamera != null ? _playerCamera : Camera.main;
        }

        private Vector3 GetCrosshairWorldPoint(float maxDist)
        {
            Camera cam = GetActiveViewCamera();
            if (cam == null)
                return GetSpawnPositionInFrontOfPlayer(maxDist * 0.5f);

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, maxDist, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;

            return ray.origin + ray.direction * (maxDist * 0.6f);
        }

        private static Quaternion LookAtFlat(Vector3 dir)
        {
            dir.y = 0f;
            return dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
        }

        private static string ShortStateName(BehaviorState state)
        {
            if (state == null)
                return "<none>";

            string name = state.GetType().Name;
            if (name.StartsWith("Nemesis", StringComparison.Ordinal))
                name = name.Substring("Nemesis".Length);
            if (name.EndsWith("State", StringComparison.Ordinal) && name.Length > "State".Length)
                name = name.Substring(0, name.Length - "State".Length);
            return name;
        }

        private void ResolveSceneServicesIfNeeded()
        {
            if (_playerView != null && _playerHealth != null && _sceneScope != null)
                return;

            if (Time.unscaledTime < _nextServiceResolveAt)
                return;

            _nextServiceResolveAt = Time.unscaledTime + 0.5f;
            ResolveSceneServices();
        }

        private void ResolveSceneServices()
        {
            if (_playerView == null)
                _playerView = FindFirstObjectByType<PlayerView>();

            if (_playerView != null)
            {
                if (_playerCamera == null && _playerView.PlayerCamera != null)
                    _playerCamera = _playerView.PlayerCamera.GetComponent<Camera>();
                if (_controlBlocker == null)
                    _controlBlocker = _playerView.GetComponentInParent<PlayerControlBlocker>() ?? _playerView.GetComponentInChildren<PlayerControlBlocker>(true);
                if (_cursorLock == null)
                    _cursorLock = _playerView.GetComponentInParent<CursorLock>() ?? _playerView.GetComponentInChildren<CursorLock>(true);

                if (_playerHealth == null)
                {
                    PlayerLifetimeScope playerScope = _playerView.GetComponentInParent<PlayerLifetimeScope>() ?? FindFirstObjectByType<PlayerLifetimeScope>();
                    if (playerScope != null && playerScope.Container != null)
                    {
                        try { _playerHealth = playerScope.Container.Resolve<IHealth>(); }
                        catch { _playerHealth = null; }
                    }
                }
            }

            if (_sceneScope == null)
                _sceneScope = FindFirstObjectByType<GameSceneLifetimeScope>();

            if (_sceneScope != null && _sceneScope.Container != null && _threatRegistry == null)
            {
                try { _threatRegistry = _sceneScope.Container.Resolve<CombatThreatRegistry>(); }
                catch { _threatRegistry = null; }
            }

            if (_nemesisDirector == null)
                _nemesisDirector = FindFirstObjectByType<NemesisDirector>();
        }

        private void Log(string message)
        {
            string entry = $"[{Time.unscaledTime:0.0}s] {message}";
            _actionLog.Insert(0, entry);
            if (_actionLog.Count > 5)
                _actionLog.RemoveAt(_actionLog.Count - 1);
            Debug.Log($"[EnemyQASandbox] {message}");
        }

        private void EnsureStyles()
        {
            if (_boxStyle != null)
                return;

            _darkBgTex = MakeSolidTexture(new Color(0.08f, 0.09f, 0.12f, 0.88f));
            _worldTagBgTex = MakeSolidTexture(new Color(0.05f, 0.06f, 0.08f, 0.78f));

            _boxStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _darkBgTex }
            };

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                normal = { textColor = new Color(0.65f, 0.88f, 1f) }
            };

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            _smallLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                normal = { textColor = new Color(0.82f, 0.85f, 0.9f) }
            };

            _worldTagStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = _worldTagBgTex, textColor = Color.white }
            };
        }

        private static Texture2D MakeSolidTexture(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }
    }
}
