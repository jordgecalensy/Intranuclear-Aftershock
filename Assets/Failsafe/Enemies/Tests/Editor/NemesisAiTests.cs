using System;
using System.Collections.Generic;
using System.Linq;
using Failsafe.Enemies.Modular;
using Failsafe.Enemies.Nemesis;
using Failsafe.Enemies.Nemesis.Editor;
using Failsafe.Enemies.Nemesis.States;
using Failsafe.Enemies.Testing;
using Failsafe.Enemies.Testing.Editor;
using Failsafe.GameSceneServices;
using Failsafe.Player.View;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.SaveSystem;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Failsafe.Enemies.Tests.Editor
{
    public sealed class NemesisAiTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            EnemyIntelRelay.ClearForTests();
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }

            _createdObjects.Clear();
        }

        [Test]
        public void PlayerGazeSensor_IsPointWithinCone_EvaluatesAnglesAndDistance()
        {
            Vector3 viewerPos = Vector3.zero;
            Vector3 viewerForward = Vector3.forward;

            Assert.That(PlayerGazeSensor.IsPointWithinCone(viewerPos, viewerForward, new Vector3(0f, 0f, 10f), 18f, 24f), Is.True);
            Assert.That(PlayerGazeSensor.IsPointWithinCone(viewerPos, viewerForward, new Vector3(0f, 0f, -10f), 18f, 24f), Is.False);
            Assert.That(PlayerGazeSensor.IsPointWithinCone(viewerPos, viewerForward, new Vector3(10f, 0f, 10f), 18f, 24f), Is.False);
            Assert.That(PlayerGazeSensor.IsPointWithinCone(viewerPos, viewerForward, new Vector3(0f, 0f, 30f), 18f, 24f), Is.False);
        }

        [Test]
        public void Recon_PlayerSpotsAndLooksAway_VanishesWithoutIncrementingProvocation()
        {
            var rig = CreateTestRig();
            rig.Config.InitialLockoutSeconds = 0f;
            rig.Config.EvadeStealthDuration = 3.0f;

            Assert.That(rig.Director.TryTriggerReconFromZone(Vector3.zero), Is.True);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisAppearState>());

            // Complete Stealth_Exit (1.80s) -> transitions to Stalk
            StepAgent(rig.Agent, 2.0f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisStalkState>());
            Assert.That(rig.ThreatRegistry.HasActiveThreat(out _), Is.False, "Passive stalking must not block checkpoints.");

            // Brief glance (0.2s < GazeNoticeConfirmSeconds 0.55s) must NOT scare Nemesis away!
            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
            StepAgent(rig.Agent, 0.2f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisStalkState>(),
                "A brief glance must not trigger Nemesis to flee immediately.");

            // Holding gaze past confirm threshold (0.55s) -> now enters EvadeStealth
            StepAgent(rig.Agent, 0.5f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisEvadeStealthState>());

            // Player turns away before flash threshold -> Nemesis finishes stealth and vanishes peacefully
            rig.PlayerCamera.transform.rotation = Quaternion.LookRotation(-(rig.Agent.transform.position - rig.PlayerCamera.transform.position).normalized);
            StepAgent(rig.Agent, 4.5f);

            Assert.That(rig.Agent.IsVisitActive, Is.False);
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(0));
            Assert.That(rig.Director.IsHuntMode, Is.False);
        }

        [Test]
        public void Recon_SustainedGazeTriggersFlashEscape_AndIncrementsProvocation()
        {
            var rig = CreateTestRig();
            rig.Config.InitialLockoutSeconds = 0f;
            rig.Config.GazeSecondsBeforeFlashCharge = 1.6f;

            Assert.That(rig.Director.ForceStartReconEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisStalkState>());

            // Player locks gaze directly on Nemesis
            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
            StepAgent(rig.Agent, 0.7f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisEvadeStealthState>());

            // Hold gaze past 1.6s -> transitions into FlashEscape (Charging)
            StepAgent(rig.Agent, 1.3f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>());
            var flashState = (NemesisFlashEscapeState)rig.Agent.CurrentState;
            Assert.That(flashState.CurrentPhase, Is.EqualTo(NemesisFlashEscapeState.Phase.Charging));

            // Keep staring through accelerated charge + flash fire + vanish -> ProvocationCount == 1
            StepAgent(rig.Agent, 5.0f);
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(1));
            Assert.That(rig.Agent.IsVisitActive, Is.False);
        }

        [Test]
        public void Recon_StaysCloakedDuringStalk_AndOnlyDecloaksWhenFlashing()
        {
            var rig = CreateTestRig();
            rig.Config.StalkCloakAmount = 0.84f;
            rig.Config.GazeSecondsBeforeFlashCharge = 0.8f;

            Assert.That(rig.Director.ForceStartReconEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);

            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisStalkState>());
            Assert.That(rig.Agent.Cloak.CloakAmount, Is.GreaterThanOrEqualTo(0.80f),
                "Nemesis must remain in optical stealth while stalking.");

            // Player holds gaze -> Nemesis drops stealth (cloak -> 0) as she charges chest flash!
            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
            StepAgent(rig.Agent, 1.2f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>());
            Assert.That(rig.Agent.Cloak.CloakAmount, Is.LessThan(0.15f),
                "Nemesis must drop cloak when spotted and initiating flash escape.");
        }

        [Test]
        public void Recon_PlayerApproachesPointBlank_ImmediatelyUncloaksAndFlashes_AndNextVisitSpawnsHunt()
        {
            var rig = CreateTestRig();
            rig.Config.ProvocationsBeforeHunt = 2;
            rig.Config.CloseProximityFlashDistance = 4.2f;
            Assert.That(rig.Config.TransformImmediatelyOnFinalProvocation, Is.False);
            Assert.That(rig.Config.AbortFlashChargeOnLookAway, Is.False);

            // Visit 1: player walks right up point-blank (1.5m) facing away from Nemesis -> must NOT ignore or vanish silently!
            Assert.That(rig.Director.ForceNextEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisStalkState>());

            rig.PlayerRoot.transform.position = rig.Agent.transform.position + Vector3.forward * 1.5f;
            rig.PlayerCamera.transform.rotation = Quaternion.LookRotation(Vector3.forward); // looking away!
            StepAgent(rig.Agent, 0.15f);

            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>(),
                "Walking point-blank up to Nemesis must immediately trigger uncloak + flash escape instead of ignoring the player.");

            // Must NOT abort flash charge even while player is looking away
            StepAgent(rig.Agent, 4.0f);
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(1));
            Assert.That(rig.Agent.IsVisitActive, Is.False);

            // Visit 2 (final provocation 2/2): still flashes and vanishes, activating Hunt Mode for the NEXT visit
            Assert.That(rig.Director.ForceNextEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);
            rig.PlayerRoot.transform.position = rig.Agent.transform.position + Vector3.forward * 2.0f;
            StepAgent(rig.Agent, 0.15f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>(),
                "Final provocation must still play flash escape and vanish.");

            StepAgent(rig.Agent, 4.0f);
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(2));
            Assert.That(rig.Director.IsHuntMode, Is.True);
            Assert.That(rig.Agent.IsVisitActive, Is.False);

            // Next visit spawns right in front of the player in Hunt Ambush!
            Assert.That(rig.Director.ForceNextEncounter(), Is.True);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisAmbushState>());
        }

        [Test]
        public void PointBlankGazeAndProximity_HandlesCloseTorsoStare_AndRespectsWallsAndFloors()
        {
            var rig = CreateTestRig();
            rig.Config.ObstructionMask = 1 << 8; // Walls
            rig.Config.CloseProximityFlashDistance = 4.2f;

            rig.Agent.gameObject.SetActive(true);
            rig.Agent.transform.position = new Vector3(0f, 0f, 1.0f);

            // Standing 1.0m away looking straight horizontally at y=1.65m (between 1.45m chest and 2.05m head)
            rig.PlayerRoot.transform.position = Vector3.zero;
            rig.PlayerCamera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            rig.PlayerCamera.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            Physics.SyncTransforms();

            rig.Agent.Gaze.Tick(rig.Config, 0.1f);
            Assert.That(rig.Agent.Gaze.IsPlayerStaring, Is.True, "Staring straight at Nemesis's torso at 1m must still register as staring.");
            Assert.That(rig.Agent.Gaze.IsPlayerInCloseProximity, Is.True);

            // Player on 2nd-floor balcony (y = 3.5m) right above Nemesis (y = 0m) -> must NOT trigger close proximity
            rig.PlayerRoot.transform.position = new Vector3(0f, 3.5f, 1.0f);
            Physics.SyncTransforms();
            rig.Agent.Gaze.Tick(rig.Config, 0.1f);
            Assert.That(rig.Agent.Gaze.IsPlayerInCloseProximity, Is.False, "Different floor must not trigger close proximity.");

            // Solid wall between player and Nemesis at 2.0m -> must NOT trigger close proximity
            rig.PlayerRoot.transform.position = new Vector3(0f, 0f, -1.0f);
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(wall);
            wall.layer = 8; // Walls
            wall.transform.position = new Vector3(0f, 1.5f, 0f);
            wall.transform.localScale = new Vector3(4f, 4f, 0.4f);
            Physics.SyncTransforms();

            rig.Agent.Gaze.Tick(rig.Config, 0.1f);
            Assert.That(rig.Agent.Gaze.IsPlayerInCloseProximity, Is.False, "Solid wall must block point-blank proximity trigger.");
        }

        [Test]
        public void CoverPeekSolver_FindsCornerWithConcealedBodyAndClearHeadSight()
        {
            var config = ScriptableObject.CreateInstance<NemesisConfig>();
            _createdObjects.Add(config);
            config.ObstructionMask = 1 << 8; // Walls
            config.CoverSearchRadius = 22f;
            config.CoverMinPlayerDistance = 8f;
            config.CoverMaxPlayerDistance = 20f;
            config.PreferredStalkDistance = 11.5f;

            // Near pillar at z=4 (too close: < 8m) MUST be rejected;
            // Far pillar at z=10 (safe: >= 8m on Nemesis's side of player) MUST be chosen!
            GameObject nearPillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(nearPillar);
            nearPillar.layer = 8; // Walls
            nearPillar.transform.position = new Vector3(0f, 1.75f, 4f);
            nearPillar.transform.localScale = new Vector3(2.4f, 3.5f, 2.4f);

            GameObject farPillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(farPillar);
            farPillar.layer = 8; // Walls
            farPillar.transform.position = new Vector3(4f, 1.75f, 10f);
            farPillar.transform.localScale = new Vector3(2.4f, 3.5f, 2.4f);
            Physics.SyncTransforms();

            Vector3 playerPos = Vector3.zero;
            Vector3 playerForward = Vector3.back; // Facing away from the pillars
            Vector3 playerEye = new Vector3(0f, 1.65f, 0f);

            bool found = NemesisCoverPeekSolver.TryFindCoverPeekSpot(
                new Vector3(4f, 0f, 15f),
                playerPos,
                playerForward,
                playerEye,
                config,
                nemesisRoot: null,
                playerRoot: null,
                useNavMesh: false,
                avoidPreviousSpot: null,
                out CoverPeekSpot spot);

            Assert.That(found, Is.True);
            Assert.That(spot.IsBehindCover, Is.True, "Solver should select a real pillar corner for cover-peeking.");
            Assert.That(Vector3.Distance(spot.StandPosition, playerPos), Is.GreaterThanOrEqualTo(config.CoverMinPlayerDistance),
                "Selected cover corner must respect minimum 8m stalking distance.");
            Assert.That(Mathf.Abs(spot.PeekLeanSide), Is.GreaterThan(0.5f), "Corner peek must assign a left/right lean direction.");
            Assert.That(
                NemesisCoverPeekSolver.HasClearHeadSight(
                    spot.StandPosition,
                    playerEye,
                    config.HeadEyeHeight,
                    config.ObstructionMask,
                    null,
                    null,
                    spot.PeekLeanSide),
                Is.True,
                "Head camera at selected corner must have unobstructed line of sight to the player.");
        }

        [Test]
        public void CoverPeekSolver_StaysOnFirstFloorAndObservesPlayerOnSecondFloor()
        {
            var config = ScriptableObject.CreateInstance<NemesisConfig>();
            _createdObjects.Add(config);
            config.ObstructionMask = 1 << 8; // Walls
            config.CoverSearchRadius = 26f;
            config.CoverMinPlayerDistance = 10.5f;
            config.CoverMaxPlayerDistance = 24f;
            config.PreferredStalkDistance = 14f;

            // Player stands on a 2nd-floor balcony (y = 3.5m); Nemesis is on 1st floor (y = 0m).
            // A 1st-floor pillar sits at z=13, y=0..3.5 -> Nemesis should choose the 1st-floor pillar to observe upward!
            GameObject firstFloorPillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(firstFloorPillar);
            firstFloorPillar.layer = 8; // Walls
            firstFloorPillar.transform.position = new Vector3(3f, 1.75f, 13f);
            firstFloorPillar.transform.localScale = new Vector3(2.4f, 3.5f, 2.4f);
            Physics.SyncTransforms();

            Vector3 nemesisFirstFloor = new Vector3(5f, 0f, 17f);
            Vector3 playerSecondFloor = new Vector3(0f, 3.5f, 0f);
            Vector3 playerEye = playerSecondFloor + Vector3.up * 1.65f;

            bool found = NemesisCoverPeekSolver.TryFindCoverPeekSpot(
                nemesisFirstFloor,
                playerSecondFloor,
                Vector3.back,
                playerEye,
                config,
                nemesisRoot: null,
                playerRoot: null,
                useNavMesh: false,
                avoidPreviousSpot: null,
                out CoverPeekSpot spot);

            Assert.That(found, Is.True);
            Assert.That(spot.IsBehindCover, Is.True);
            Assert.That(spot.StandPosition.y, Is.EqualTo(0f).Within(0.25f),
                "Nemesis should remain on the 1st floor to observe the 2nd-floor player rather than rushing upstairs.");
            Assert.That(
                NemesisCoverPeekSolver.HasClearHeadSight(
                    spot.StandPosition,
                    playerEye,
                    config.HeadEyeHeight,
                    config.ObstructionMask,
                    null,
                    null,
                    spot.PeekLeanSide),
                Is.True,
                "Head camera on the 1st floor must have clear upward line of sight to the 2nd-floor player.");
        }

        [Test]
        public void FlashbangUtility_LineOfSight_IgnoresNemesisOwnCollider_AndRespectsSolidWall()
        {
            var rig = CreateTestRig();
            rig.Config.ObstructionMask = (1 << 0) | (1 << 8) | (1 << 10);

            // Place Nemesis directly in front of player camera with a solid CapsuleCollider enclosing ChestEmitter
            rig.Agent.transform.position = new Vector3(0f, 0f, 6f);
            CapsuleCollider nemesisCap = rig.Agent.gameObject.AddComponent<CapsuleCollider>();
            nemesisCap.center = new Vector3(0f, 1.15f, 0f);
            nemesisCap.radius = 0.5f;
            nemesisCap.height = 2.3f;
            rig.Agent.gameObject.SetActive(true);
            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.ChestEmitterPosition);
            Physics.SyncTransforms();

            bool flashedThroughOwnBody = FlashbangUtility.TryFlashPlayerCamera(
                rig.Agent.ChestEmitterPosition,
                20f,
                2.5f,
                requireLineOfSight: true,
                obstructionMask: rig.Config.ObstructionMask,
                ignoreSourceRoot: rig.Agent.transform);
            Assert.That(flashedThroughOwnBody, Is.True, "Nemesis's own CapsuleCollider must not block her chest flash.");

            // Place a real solid wall between player and Nemesis -> must block flash
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(wall);
            wall.layer = 8; // Walls
            wall.transform.position = new Vector3(0f, 1.5f, 3f);
            wall.transform.localScale = new Vector3(4f, 4f, 0.5f);
            Physics.SyncTransforms();

            bool flashedThroughWall = FlashbangUtility.TryFlashPlayerCamera(
                rig.Agent.ChestEmitterPosition,
                20f,
                2.5f,
                requireLineOfSight: true,
                obstructionMask: rig.Config.ObstructionMask,
                ignoreSourceRoot: rig.Agent.transform);
            Assert.That(flashedThroughWall, Is.False, "A solid wall must block the flash.");
        }

        [Test]
        public void VisualSensor_IgnoresTriggerZonesBetweenEnemyAndPlayer()
        {
            var playerRoot = new GameObject("VisTestPlayer");
            _createdObjects.Add(playerRoot);
            playerRoot.layer = 6;
            playerRoot.transform.position = new Vector3(0f, 0f, 8f);
            SphereCollider playerCol = playerRoot.AddComponent<SphereCollider>();
            playerCol.radius = 0.5f;
            playerCol.center = new Vector3(0f, 1.2f, 0f);

            var chestPoint = new GameObject("Sensor_Point_Chest");
            chestPoint.transform.SetParent(playerRoot.transform, false);
            chestPoint.transform.localPosition = new Vector3(0f, 1.2f, 0f);

            var triggerWall = new GameObject("BlockingTriggerZone");
            _createdObjects.Add(triggerWall);
            triggerWall.layer = 0; // Default
            triggerWall.transform.position = new Vector3(0f, 1.2f, 4f);
            BoxCollider trig = triggerWall.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.size = new Vector3(10f, 4f, 2f);

            var enemyGo = new GameObject("VisTestEnemy");
            _createdObjects.Add(enemyGo);
            enemyGo.layer = 10;
            enemyGo.transform.position = Vector3.zero;
            enemyGo.transform.rotation = Quaternion.identity;

            VisualSensor sensor = enemyGo.AddComponent<VisualSensor>();
            sensor.SetDistance(20f);
            sensor.SetAngle(45f);
            sensor.Target = playerRoot.transform;
            var so = new SerializedObject(sensor);
            so.FindProperty("_targets").arraySize = 1;
            so.FindProperty("_targets").GetArrayElementAtIndex(0).objectReferenceValue = chestPoint.transform;
            so.FindProperty("_ignoreLayer").intValue = 1 << 10;
            so.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();

            Transform visible = sensor.GetBestVisiblePointWithChestOverride();
            Assert.That(visible, Is.EqualTo(chestPoint.transform), "VisualSensor must ignore isTrigger colliders.");
        }

        [Test]
        public void Recon_LookingAwayDuringFlashCharge_ByDefaultDoesNotAbortFlash()
        {
            var rig = CreateTestRig();
            rig.Config.GazeSecondsBeforeFlashCharge = 1.0f;
            Assert.That(rig.Config.AbortFlashChargeOnLookAway, Is.False,
                "Flash charge must not abort on look-away by default.");

            Assert.That(rig.Director.ForceStartReconEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);

            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
            StepAgent(rig.Agent, 1.3f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>());

            // Player immediately looks completely away mid-charge -> flash STILL completes, increments provocation, and vanishes!
            rig.PlayerCamera.transform.rotation = Quaternion.LookRotation(-(rig.Agent.transform.position - rig.PlayerCamera.transform.position).normalized);
            StepAgent(rig.Agent, 4.5f);
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(1));
            Assert.That(rig.Agent.IsVisitActive, Is.False);
        }

        [Test]
        public void Recon_LookingAwayDuringFlashCharge_AbortsChargeWithoutProvocation()
        {
            var rig = CreateTestRig();
            rig.Config.AbortFlashChargeOnLookAway = true;
            rig.Config.GazeSecondsBeforeFlashCharge = 1.2f;

            Assert.That(rig.Director.ForceStartReconEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);

            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
            StepAgent(rig.Agent, 1.5f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>());

            // Look away mid-charge -> aborts back to EvadeStealth without detonating flash
            rig.PlayerCamera.transform.rotation = Quaternion.LookRotation(-(rig.Agent.transform.position - rig.PlayerCamera.transform.position).normalized);
            StepAgent(rig.Agent, 0.2f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisEvadeStealthState>());
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(0));
        }

        [Test]
        public void EmpHit_SuppressesCloakAndInterruptsFlashCharge()
        {
            var rig = CreateTestRig();
            rig.Config.GazeSecondsBeforeFlashCharge = 1.0f;
            rig.Config.EmpCloakDisableDuration = 4.0f;

            Assert.That(rig.Director.ForceStartReconEncounter(), Is.True);
            StepAgent(rig.Agent, 2.0f);

            FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
            StepAgent(rig.Agent, 1.3f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashEscapeState>());

            // EMP blast hits Nemesis during Flash_Charge
            rig.Agent.OnEmpHit(Vector3.forward, 3f);
            StepAgent(rig.Agent, 0.1f);

            Assert.That(rig.Agent.Cloak.IsCloakSuppressedByEmp, Is.True);
            Assert.That(rig.Agent.Cloak.CloakAmount, Is.EqualTo(0f));
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisEvadeStealthState>());
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(0));
        }

        [Test]
        public void Escalation_ThreeProvocationsActivateHuntMode_AndBlocksSavesOnlyDuringHunt()
        {
            var rig = CreateTestRig();
            rig.Config.InitialLockoutSeconds = 0f;
            rig.Config.ReconVisitCooldownSeconds = 0f;
            rig.Config.ProvocationsBeforeHunt = 3;
            rig.Config.GazeSecondsBeforeFlashCharge = 0.5f;
            rig.Config.HuntReturnIntervalMin = 2.0f;
            rig.Config.HuntReturnIntervalMax = 2.0f;
            rig.Config.HuntChaseDuration = 5.0f;

            // Provocations 1, 2, AND 3 all play FlashEscape and vanish; provocation 3/3 arms Hunt Mode for the NEXT encounter
            for (int i = 0; i < 3; i++)
            {
                Assert.That(rig.Director.ForceNextEncounter(), Is.True);
                StepAgent(rig.Agent, 2.0f);
                FaceCameraAt(rig.PlayerCamera.transform, rig.Agent.transform.position + Vector3.up * 1.45f);
                StepAgent(rig.Agent, 6.0f);
                Assert.That(rig.Director.ProvocationCount, Is.EqualTo(i + 1));
                Assert.That(rig.Agent.IsVisitActive, Is.False, "Nemesis must flash and vanish on provocation " + (i + 1));
                Assert.That(rig.Director.IsHuntMode, Is.EqualTo(i == 2));
            }

            Assert.That(rig.ThreatRegistry.HasActiveThreat(out _), Is.False, "No active threat between visits.");

            // Next encounter (via hunt return timer) spawns in front of the player in Hunt Ambush!
            rig.Director.Tick(2.5f);
            Assert.That(rig.Agent.IsVisitActive, Is.True);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisAmbushState>());
            Vector3 camForwardFlat = rig.PlayerCamera.transform.forward;
            camForwardFlat.y = 0f;
            float inFrontDot = Vector3.Dot(camForwardFlat.normalized, (rig.Agent.transform.position - rig.PlayerRoot.transform.position).normalized);
            Assert.That(inFrontDot, Is.GreaterThan(0.2f), "Hunt Ambush must spawn in front of the player camera.");
            Assert.That(rig.ThreatRegistry.HasActiveThreat(out string reason), Is.True, "Hunt ambush must block checkpoint saves.");
            Assert.That(reason, Does.Contain("Nemesis"));

            // Transform finishes -> enters Chase
            StepAgent(rig.Agent, 2.2f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisChaseState>());
            Assert.That(rig.ThreatRegistry.HasActiveThreat(out _), Is.True);

            // Move player into SlashCombo range -> transitions to CombatAttack selecting SlashCombo
            rig.PlayerRoot.transform.position = rig.Agent.transform.position + Vector3.forward * 2.1f;
            StepAgent(rig.Agent, 0.2f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisCombatAttackState>());
            var atkState = (NemesisCombatAttackState)rig.Agent.CurrentState;
            Assert.That(atkState.IsSlashCombo, Is.True);
            Assert.That(rig.Agent.Animator.IsUpperBodyAttackActive, Is.True, "Melee attack must play on UpperBody layer.");
            Assert.That(atkState.IsPursuingDuringAttack, Is.True, "Nemesis must keep moving toward the player during her swing when > AttackStopDistance.");

            // Player steps inside AttackStopDistance (1.55m) -> pauses forward push so Nemesis never clips into player!
            rig.PlayerRoot.transform.position = rig.Agent.transform.position + Vector3.forward * 1.2f;
            StepAgent(rig.Agent, 0.1f);
            Assert.That(atkState.IsPursuingDuringAttack, Is.False);
            Assert.That(rig.Agent.Animator.IsUpperBodyAttackActive, Is.True);

            // Player tries to back away mid-swing (2.6m) -> immediately resumes pursuit while still swinging!
            rig.PlayerRoot.transform.position = rig.Agent.transform.position + Vector3.forward * 2.6f;
            StepAgent(rig.Agent, 0.1f);
            Assert.That(atkState.IsPursuingDuringAttack, Is.True, "Backing away mid-swing must be chased continuously.");
        }

        private sealed class TestDamageableReceiver : MonoBehaviour, IDamageable
        {
            public float TotalDamageReceived;
            public int HitCount;
            public void TakeDamage(IDamage damage)
            {
                if (damage is DamageInfo info)
                    TotalDamageReceived += info.Amount;
                HitCount++;
            }
        }

        [Test]
        public void CombatAttacks_SlashComboAndImpale_LandCleanlyAtStandingStopDistance_AndRespectWalls()
        {
            var rig = CreateTestRig();
            rig.Config.ObstructionMask = 1 << 8; // Walls
            rig.Config.SlashComboHitDamage = 35f;
            rig.Config.ImpaleDamage = 65f;

            CapsuleCollider playerCol = rig.PlayerRoot.AddComponent<CapsuleCollider>();
            playerCol.radius = 0.4f;
            playerCol.height = 2.0f;
            playerCol.center = new Vector3(0f, 1.0f, 0f);
            TestDamageableReceiver receiver = rig.PlayerRoot.AddComponent<TestDamageableReceiver>();

            Assert.That(rig.Director.ForceStartHuntAmbush(), Is.True);
            StepAgent(rig.Agent, 2.2f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisChaseState>());

            // 1. Standing at AttackStopDistance (1.55m) -> SlashCombo (X-attack) hits TWICE (2 distinct windows)
            rig.Agent.transform.position = Vector3.zero;
            rig.Agent.transform.rotation = Quaternion.identity;
            rig.PlayerRoot.transform.position = new Vector3(0f, 0f, rig.Config.AttackStopDistance);
            Physics.SyncTransforms();

            StepAgent(rig.Agent, 0.1f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisCombatAttackState>());
            Assert.That(((NemesisCombatAttackState)rig.Agent.CurrentState).IsSlashCombo, Is.True);

            rig.Agent.Animator.OnMeleeHitWindowOpen();
            StepAgent(rig.Agent, 0.1f);
            rig.Agent.Animator.OnMeleeHitWindowClose();
            Assert.That(receiver.HitCount, Is.EqualTo(1), "First X-slash window must hit standing player at AttackStopDistance.");
            Assert.That(receiver.TotalDamageReceived, Is.EqualTo(35f).Within(0.01f));

            rig.Agent.Animator.OnMeleeHitWindowOpen();
            StepAgent(rig.Agent, 0.1f);
            rig.Agent.Animator.OnMeleeHitWindowClose();
            Assert.That(receiver.HitCount, Is.EqualTo(2), "Second X-slash window must hit standing player at AttackStopDistance.");
            Assert.That(receiver.TotalDamageReceived, Is.EqualTo(70f).Within(0.01f));

            // Finish SlashCombo + cooldown -> returns to Chase
            rig.Agent.Animator.OnMeleeAttackFinished();
            rig.PlayerRoot.transform.position = rig.Agent.transform.position + Vector3.forward * (rig.Config.ImpaleRange + 1f);
            Physics.SyncTransforms();
            StepAgent(rig.Agent, rig.Config.AttackCooldown + 0.15f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisChaseState>());

            // 2. Standing at 2.65m (> SlashComboRange 2.25m, <= ImpaleRange 3.15m) -> Impale hits ONCE for 65 dmg!
            rig.PlayerRoot.transform.position = new Vector3(0f, 0f, 2.65f);
            Physics.SyncTransforms();
            StepAgent(rig.Agent, 0.1f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisCombatAttackState>());
            Assert.That(((NemesisCombatAttackState)rig.Agent.CurrentState).IsSlashCombo, Is.False);

            rig.Agent.Animator.OnMeleeHitWindowOpen();
            StepAgent(rig.Agent, 0.1f);
            rig.Agent.Animator.OnMeleeHitWindowClose();
            Assert.That(receiver.HitCount, Is.EqualTo(3), "Impale must reliably hit at 2.65m.");
            Assert.That(receiver.TotalDamageReceived, Is.EqualTo(135f).Within(0.01f));

            // 3. Solid wall between Nemesis and player -> strike must deal ZERO damage
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(wall);
            wall.layer = 8; // Walls
            wall.transform.position = new Vector3(0f, 1.5f, 1.2f);
            wall.transform.localScale = new Vector3(4f, 4f, 0.4f);
            Physics.SyncTransforms();

            rig.Agent.Animator.OnMeleeHitWindowOpen();
            StepAgent(rig.Agent, 0.1f);
            rig.Agent.Animator.OnMeleeHitWindowClose();
            Assert.That(receiver.HitCount, Is.EqualTo(3), "Solid wall must block melee strike.");
        }

        [Test]
        public void FlashbangCounterplay_ForcesTerminalBurnout_AndRetiresNemesisPermanently()
        {
            var rig = CreateTestRig();
            rig.Config.BurnoutDespawnDelay = 0.3f;

            Assert.That(rig.Director.ForceStartHuntAmbush(), Is.True);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisAmbushState>());

            // External flashbang (e.g. Borzoi flashbang or player flashbang) hits Nemesis
            rig.Agent.OnFlashbangDetonated(rig.Agent.transform.position, 10f, 3f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashBurnoutState>());
            Assert.That(rig.Agent.CurrentState.IsTerminal, Is.True);
            Assert.That(rig.Director.IsPermanentlyBurnedOut, Is.True);

            // Stasis / Disable cannot override terminal burnout state
            rig.Agent.DisableAgent(5f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisFlashBurnoutState>());

            // After Stun_FlashBurnout (2.5s) + delay -> permanently deactivated
            StepAgent(rig.Agent, 3.2f);
            Assert.That(rig.Agent.IsVisitActive, Is.False);
            Assert.That(rig.Agent.gameObject.activeSelf, Is.False);
            Assert.That(rig.Director.ForceStartReconEncounter(), Is.False);
            Assert.That(rig.Director.ForceStartHuntAmbush(), Is.False);
        }

        [Test]
        public void NormalWeaponDamage_DoesNotKillNemesis_OnlyEmitsFeedbackEvent()
        {
            var rig = CreateTestRig();
            bool absorbed = false;
            rig.Agent.NormalDamageAbsorbed += _ => absorbed = true;

            Assert.That(rig.Director.ForceStartHuntAmbush(), Is.True);
            rig.Agent.TakeDamage(new DamageInfo(9999f, DamageType.Physical, DamageApplicationKind.Contact));

            Assert.That(absorbed, Is.True);
            Assert.That(rig.Agent.IsBurnedOut, Is.False);
            Assert.That(rig.Agent.IsVisitActive, Is.True);
        }

        [Test]
        public void Hunt_DisableAndStasisExpireIndependentlyAndKeepBlockingSaves()
        {
            var rig = CreateTestRig();
            Assert.That(rig.Director.ForceStartHuntAmbush(), Is.True);
            rig.Agent.SetStasisLock(true);
            StepAgent(rig.Agent, 0.3f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisDisabledState>());
            Assert.That(rig.ThreatRegistry.HasActiveThreat(out _), Is.True);
            rig.Agent.DisableAgent(1f);
            rig.Agent.SetStasisLock(false);
            StepAgent(rig.Agent, 0.5f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisDisabledState>());
            StepAgent(rig.Agent, 0.6f);
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisAmbushState>());
            rig.Agent.AbortVisitImmediate();
            Assert.That(rig.Agent.CurrentState, Is.Null);
            Assert.That(rig.ThreatRegistry.HasActiveThreat(out _), Is.False);
        }

        [Test]
        public void Hunt_CannotStartStrikeAcrossFloorsOrThroughWall()
        {
            var rig = CreateTestRig();
            rig.Config.ObstructionMask = 1 << 8;
            Assert.That(rig.Director.ForceStartHuntAmbush(), Is.True);
            var origin = rig.Agent.transform.position;
            rig.PlayerRoot.transform.position = origin + Vector3.up * 4f;
            Assert.That(rig.Agent.IsPlayerWithinAttackRange(), Is.False);
            rig.PlayerRoot.transform.position = origin + Vector3.forward * 2f;
            Physics.SyncTransforms();
            Assert.That(rig.Agent.IsPlayerWithinAttackRange(), Is.True);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _createdObjects.Add(wall);
            wall.layer = 8;
            wall.transform.position = origin + Vector3.up * 1.25f + Vector3.forward;
            Physics.SyncTransforms();
            Assert.That(rig.Agent.IsPlayerWithinAttackRange(), Is.False);
        }

        [Test]
        public void Director_CooldownsSurviveRestoreAndZonesCannotSkipHuntTimer()
        {
            var rig = CreateTestRig();
            rig.Config.InitialLockoutSeconds = 0f;
            var checkpoint = new RunCheckpointData();
            checkpoint.EnsureInitialized();
            checkpoint.nemesis.hasState = true;
            checkpoint.nemesis.hasCooldownState = true;
            checkpoint.nemesis.reconCooldownRemaining = 7f;
            rig.Director.RestoreAsync(checkpoint, null).GetAwaiter().GetResult();
            rig.Director.Tick(2f);
            Assert.That(rig.Director.TryTriggerReconFromZone(Vector3.zero), Is.False);
            rig.Director.Capture(checkpoint);
            Assert.That(checkpoint.nemesis.reconCooldownRemaining, Is.EqualTo(5f));

            checkpoint.nemesis.isHuntMode = true;
            checkpoint.nemesis.huntReturnTimer = 8f;
            rig.Director.RestoreAsync(checkpoint, null).GetAwaiter().GetResult();
            rig.Director.Tick(6f);
            rig.Director.Capture(checkpoint);
            rig.Director.ResetRunState();
            rig.Director.RestoreAsync(checkpoint, null).GetAwaiter().GetResult();
            Assert.That(rig.Director.HuntReturnTimer, Is.EqualTo(2f));
            Assert.That(rig.Director.TryTriggerReconFromZone(Vector3.zero), Is.False);
            rig.Director.Tick(2.1f);
            Assert.That(rig.Agent.IsVisitActive, Is.True);
        }

        [Test]
        public void Director_SaveAndRestore_RoundTripsProvocationHuntAndBurnoutState()
        {
            var rig = CreateTestRig();
            rig.Config.InitialLockoutSeconds = 300f;
            rig.Config.ProvocationsBeforeHunt = 3;

            rig.Director.Tick(180f);
            Assert.That(rig.Director.IsGracePeriodElapsed, Is.False);

            var checkpoint = new RunCheckpointData();
            rig.Director.ForceStartHuntAmbush();
            rig.Director.Capture(checkpoint);

            Assert.That(checkpoint.nemesis.hasState, Is.True);
            Assert.That(checkpoint.nemesis.graceElapsedSeconds, Is.EqualTo(180f).Within(0.01f));
            Assert.That(checkpoint.nemesis.isHuntMode, Is.True);
            Assert.That(checkpoint.nemesis.provocationCount, Is.GreaterThanOrEqualTo(3));

            rig.Director.ResetRunState();
            Assert.That(rig.Director.IsHuntMode, Is.False);
            Assert.That(rig.Director.ProvocationCount, Is.EqualTo(0));

            rig.Director.RestoreAsync(checkpoint, null).GetAwaiter().GetResult();
            Assert.That(rig.Director.GraceElapsedSeconds, Is.EqualTo(180f).Within(0.01f));
            Assert.That(rig.Director.IsHuntMode, Is.True);
            Assert.That(rig.Director.ProvocationCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(rig.Agent.IsVisitActive, Is.False, "Restore despawns active encounter cleanly.");
        }

        [Test]
        public void GeneratedAssets_ControllerClipsAndPrefabs_AreCompleteAndWired()
        {
            NemesisConfig config = AssetDatabase.LoadAssetAtPath<NemesisConfig>(NemesisAssetBuilder.ConfigAssetPath);
            Assert.That(config, Is.Not.Null, "NemesisConfig.asset must exist.");

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(NemesisAssetBuilder.ControllerAssetPath);
            Assert.That(controller, Is.Not.Null, "Nemesis.controller must exist.");
            Assert.That(controller.layers.Length, Is.EqualTo(2), "Nemesis.controller must have Base Layer + UpperBody split layer.");

            AvatarMask upperMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(NemesisAssetBuilder.UpperBodyMaskAssetPath);
            Assert.That(upperMask, Is.Not.Null, "NemesisUpperBody.mask must exist.");
            Assert.That(controller.layers[1].name, Is.EqualTo("UpperBody"));
            Assert.That(controller.layers[1].avatarMask, Is.EqualTo(upperMask));
            Assert.That(controller.layers[1].blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));

            bool hasActiveSpine = false;
            bool hasInactiveLegOrPelvis = false;
            for (int i = 0; i < upperMask.transformCount; i++)
            {
                string p = upperMask.GetTransformPath(i);
                bool active = upperMask.GetTransformActive(i);
                if (active && p.IndexOf("Spine", StringComparison.OrdinalIgnoreCase) >= 0)
                    hasActiveSpine = true;
                if (!active && (p.IndexOf("Thigh", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                p.IndexOf("Pelvis", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                p.IndexOf("Foot", StringComparison.OrdinalIgnoreCase) >= 0))
                    hasInactiveLegOrPelvis = true;
            }
            Assert.That(hasActiveSpine, Is.True, "UpperBody mask must enable Spine/upper body bones.");
            Assert.That(hasInactiveLegOrPelvis, Is.True, "UpperBody mask must leave lower body / leg bones driven by Base Layer.");

            var upperStates = controller.layers[1].stateMachine.states.Select(s => s.state.name).ToHashSet();
            Assert.That(upperStates.Contains("UpperBody_Empty"), Is.True);
            Assert.That(upperStates.Contains("Nemesis_Attack_Impale"), Is.True);
            Assert.That(upperStates.Contains("Nemesis_Attack_SlashCombo"), Is.True);

            ChildAnimatorState[] states = controller.layers[0].stateMachine.states;
            Assert.That(states.Length, Is.EqualTo(12), "Nemesis.controller must contain all 12 Nemesis states.");

            var stateMap = states.ToDictionary(s => s.state.name, s => s.state);
            string[] expectedLoops = { "Nemesis_Idle_Recon", "Nemesis_Walk_Stalk", "Nemesis_Idle_Combat", "Nemesis_Run_Chase" };
            foreach (string loopName in expectedLoops)
            {
                Assert.That(stateMap.ContainsKey(loopName), Is.True, $"Missing state {loopName}");
                var clip = stateMap[loopName].motion as AnimationClip;
                Assert.That(clip, Is.Not.Null, $"State {loopName} missing AnimationClip");
                Assert.That(clip.isLooping, Is.True, $"Clip {loopName} must loop.");
            }

            AssertHasEvent(stateMap["Nemesis_Stealth_Enter"].motion as AnimationClip, nameof(NemesisAnimator.OnStealthCloakStart));
            AssertHasEvent(stateMap["Nemesis_Flash_Fire"].motion as AnimationClip, nameof(NemesisAnimator.OnFlashFireDetonate));
            AssertHasEvent(stateMap["Nemesis_Transform_ToCombat"].motion as AnimationClip, nameof(NemesisAnimator.OnTransformFinished));
            AssertHasEvent(stateMap["Nemesis_Attack_Impale"].motion as AnimationClip, nameof(NemesisAnimator.OnMeleeHitWindowOpen));
            AssertHasEvent(stateMap["Nemesis_Attack_SlashCombo"].motion as AnimationClip, nameof(NemesisAnimator.OnMeleeHitWindowOpen), expectedCount: 2);
            AssertHasEvent(stateMap["Nemesis_Stun_FlashBurnout"].motion as AnimationClip, nameof(NemesisAnimator.OnBurnoutBladesStowed));

            GameObject agentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NemesisAssetBuilder.AgentPrefabPath);
            Assert.That(agentPrefab, Is.Not.Null, "Nemesis.prefab must exist.");
            NemesisAgent agent = agentPrefab.GetComponent<NemesisAgent>();
            Assert.That(agent, Is.Not.Null);
            Assert.That(agent.Config, Is.EqualTo(config));
            Assert.That(agentPrefab.GetComponentsInChildren<MeleeHitbox>(true).Length, Is.EqualTo(4), "All 4 blade arms must carry MeleeHitbox.");

            // Sample Nemesis_Attack_Impale at peak extension (f20) on a temporary instance and verify all 4 blade
            // hitboxes extend forward along +Z past 2.15m so Impale reliably reaches a player standing at AttackStopDistance+!
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(agentPrefab);
            _createdObjects.Add(instance);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Transform modelRoot = instance.transform.Find("Model");
            Assert.That(modelRoot, Is.Not.Null);
            AnimationClip impaleClip = stateMap["Nemesis_Attack_Impale"].motion as AnimationClip;
            Assert.That(impaleClip, Is.Not.Null);
            impaleClip.SampleAnimation(modelRoot.gameObject, impaleClip.length * (20f / 45f));

            MeleeHitbox[] instHitboxes = instance.GetComponentsInChildren<MeleeHitbox>(true);
            float maxBladeForwardZ = 0f;
            for (int i = 0; i < instHitboxes.Length; i++)
            {
                CapsuleCollider cap = instHitboxes[i].GetComponent<CapsuleCollider>();
                Vector3 scale = cap.transform.lossyScale;
                float axisScale = Mathf.Abs(scale[cap.direction]);
                float radScale = Mathf.Max(Mathf.Abs(scale[(cap.direction + 1) % 3]), Mathf.Abs(scale[(cap.direction + 2) % 3]));
                float worldRadius = cap.radius * radScale;
                Vector3 localAxis = cap.direction == 0 ? Vector3.right : (cap.direction == 1 ? Vector3.up : Vector3.forward);
                float halfSeg = Mathf.Max(0f, cap.height * axisScale * 0.5f - worldRadius);
                Vector3 center = cap.transform.TransformPoint(cap.center);
                Vector3 worldAxis = cap.transform.rotation * localAxis;
                Vector3 endA = center - worldAxis * halfSeg;
                Vector3 endB = center + worldAxis * halfSeg;
                float tipZ = Mathf.Max(endA.z, endB.z) + worldRadius;
                maxBladeForwardZ = Mathf.Max(maxBladeForwardZ, tipZ);
            }

            Assert.That(maxBladeForwardZ, Is.GreaterThanOrEqualTo(2.15f),
                $"Impale blade hitboxes must reach >= 2.15m forward at peak stab (measured {maxBladeForwardZ:F2}m).");
            Assert.That(config.AttackStopDistance, Is.GreaterThanOrEqualTo(1.50f),
                "AttackStopDistance must prevent Nemesis from clipping into the player's camera.");

            GameObject directorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NemesisAssetBuilder.DirectorPrefabPath);
            Assert.That(directorPrefab, Is.Not.Null, "NemesisDirector.prefab must exist.");
            Assert.That(directorPrefab.GetComponent<NemesisDirector>(), Is.Not.Null);
        }

        [Test]
        public void QaSandboxScene_HasPersistedNavMeshAndCompleteDebugWiring()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(EnemyQASceneBuilder.ScenePath), Is.Not.Null,
                "Enemy_AI_QA_Sandbox.unity must exist.");
            Assert.That(AssetDatabase.LoadAssetAtPath<NavMeshData>(EnemyQASceneBuilder.NavMeshAssetPath), Is.Not.Null,
                "Persisted NavMeshData asset must exist.");

            Scene loaded = EditorSceneManager.OpenScene(EnemyQASceneBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = loaded.GetRootGameObjects();
                NavMeshSurface surface = roots.Select(r => r.GetComponentInChildren<NavMeshSurface>(true)).FirstOrDefault(c => c != null);
                Assert.That(surface, Is.Not.Null, "NavMeshSurface must exist in QA scene.");
                Assert.That(surface.navMeshData, Is.Not.Null, "NavMeshSurface must reference persisted NavMeshData.");

                EnemyTestSandboxController sandbox = roots.Select(r => r.GetComponentInChildren<EnemyTestSandboxController>(true)).FirstOrDefault(c => c != null);
                Assert.That(sandbox, Is.Not.Null, "EnemyTestSandboxController must exist in QA scene.");

                var so = new SerializedObject(sandbox);
                Assert.That(so.FindProperty("_mastiffPrefab").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_borzoiPrefab").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_walkerPrefab").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_spiderPrefab").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_nemesisDirector").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_nemesisTriggerZone").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_patrolRoutePoints").arraySize, Is.GreaterThanOrEqualTo(4));

                Assert.That(roots.Any(r => r.GetComponentInChildren<GameSceneLifetimeScope>(true) != null), Is.True);
                Assert.That(roots.Any(r => r.GetComponentInChildren<SignalManager>(true) != null), Is.True);
                Assert.That(roots.Any(r => r.GetComponentInChildren<PlayerView>(true) != null), Is.True);
            }
            finally
            {
                EditorSceneManager.CloseScene(loaded, removeScene: true);
            }
        }

        private static void AssertHasEvent(AnimationClip clip, string functionName, int expectedCount = 1)
        {
            Assert.That(clip, Is.Not.Null);
            int count = clip.events.Count(e => e.functionName == functionName);
            Assert.That(count, Is.EqualTo(expectedCount), $"Clip '{clip.name}' expected {expectedCount} '{functionName}' event(s), found {count}.");
        }

        private static void StepAgent(NemesisAgent agent, float totalSeconds, float step = 0.05f)
        {
            float remaining = totalSeconds;
            while (remaining > 0f && agent.IsVisitActive)
            {
                float dt = Mathf.Min(step, remaining);
                agent.Tick(dt);
                remaining -= dt;
            }
        }

        private static void FaceCameraAt(Transform cameraTransform, Vector3 targetWorldPos)
        {
            Vector3 dir = targetWorldPos - cameraTransform.position;
            cameraTransform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        private TestRig CreateTestRig()
        {
            NemesisConfig config = ScriptableObject.CreateInstance<NemesisConfig>();
            config.ObstructionMask = 0; // No physics obstacles in empty EditMode scene
            _createdObjects.Add(config);

            var playerRoot = new GameObject("TestPlayer");
            _createdObjects.Add(playerRoot);
            playerRoot.transform.position = Vector3.zero;
            playerRoot.transform.rotation = Quaternion.identity;

            var camGo = new GameObject("TestPlayerCamera");
            camGo.transform.SetParent(playerRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            Camera cam = camGo.AddComponent<Camera>();

            var playerView = playerRoot.AddComponent<PlayerView>();
            playerView.PlayerTransform = playerRoot.transform;
            playerView.PlayerCamera = camGo.transform;

            var agentGo = new GameObject("TestNemesisAgent");
            _createdObjects.Add(agentGo);
            agentGo.AddComponent<NemesisAnimator>();
            agentGo.AddComponent<NemesisCloakController>();
            agentGo.AddComponent<PlayerGazeSensor>();
            NemesisAgent agent = agentGo.AddComponent<NemesisAgent>();
            agent.Initialize(config);
            agent.BindPlayer(playerView, cam);

            var threatRegistry = new CombatThreatRegistry();
            var directorGo = new GameObject("TestNemesisDirector");
            _createdObjects.Add(directorGo);
            NemesisDirector director = directorGo.AddComponent<NemesisDirector>();
            director.BindServices(threatRegistry, null);
            director.ConfigureRuntime(config, agent, agentIsSceneInstance: true, useNavMeshPlacement: false);
            director.BindPlayer(playerView, cam);
            agentGo.SetActive(false);

            return new TestRig
            {
                Config = config,
                PlayerRoot = playerRoot,
                PlayerCamera = cam,
                Agent = agent,
                Director = director,
                ThreatRegistry = threatRegistry
            };
        }

        [Test]
        public void StalkIntelBeacon_DispatchesPlayerCoordinatesViaUniversalIntelRelayToNearestReceiver()
        {
            var rig = CreateTestRig();
            rig.Config.EnableIntelBeacon = true;
            rig.Config.IntelScanDelaySeconds = 1.0f;
            rig.Config.IntelPingIntervalSeconds = 2.0f;
            rig.Config.IntelMaxRange = 45f;
            rig.Config.IntelMaxRecipients = 1;
            rig.Config.IntelRequireNavMeshPath = false;

            var nearReceiver = new DummyIntelReceiver(new Vector3(8f, 0f, 0f), canAccept: true);
            var farReceiver = new DummyIntelReceiver(new Vector3(25f, 0f, 0f), canAccept: true);
            EnemyIntelRelay.Register(nearReceiver);
            EnemyIntelRelay.Register(farReceiver);

            Assert.That(rig.Director.ForceNextEncounter(), Is.True);
            StepAgent(rig.Agent, 1.5f); // Finish NemesisAppearState -> NemesisStalkState
            Assert.That(rig.Agent.CurrentState, Is.InstanceOf<NemesisStalkState>());
            var stalk = (NemesisStalkState)rig.Agent.CurrentState;

            rig.PlayerRoot.transform.position = new Vector3(3f, 0f, 4f);
            StepAgent(rig.Agent, 1.2f);

            Assert.That(stalk.IntelPingsEmitted, Is.EqualTo(1));
            Assert.That(stalk.LastIntelRecipientsCount, Is.EqualTo(1));
            Assert.That(nearReceiver.ReceivedCount, Is.EqualTo(1));
            Assert.That(nearReceiver.LastReceivedPosition, Is.EqualTo(new Vector3(3f, 0f, 4f)));
            Assert.That(nearReceiver.LastSource, Is.SameAs(rig.Agent));
            Assert.That(farReceiver.ReceivedCount, Is.EqualTo(0));
        }

        private sealed class DummyIntelReceiver : IEnemyIntelReceiver
        {
            public bool CanAcceptIntelOrder { get; set; }
            public Vector3 IntelReceiverPosition { get; set; }
            public NavMeshAgent IntelNavMeshAgent => null;
            public int ReceivedCount { get; private set; }
            public Vector3 LastReceivedPosition { get; private set; }
            public object LastSource { get; private set; }

            public DummyIntelReceiver(Vector3 pos, bool canAccept)
            {
                IntelReceiverPosition = pos;
                CanAcceptIntelOrder = canAccept;
            }

            public bool TryReceiveIntelPosition(Vector3 worldPosition, object source = null)
            {
                if (!CanAcceptIntelOrder) return false;
                ReceivedCount++;
                LastReceivedPosition = worldPosition;
                LastSource = source;
                return true;
            }
        }

        private sealed class TestRig
        {
            public NemesisConfig Config;
            public GameObject PlayerRoot;
            public Camera PlayerCamera;
            public NemesisAgent Agent;
            public NemesisDirector Director;
            public CombatThreatRegistry ThreatRegistry;
        }
    }
}
