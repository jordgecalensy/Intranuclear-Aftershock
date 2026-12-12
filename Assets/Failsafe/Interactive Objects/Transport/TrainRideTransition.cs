using System;
using Cysharp.Threading.Tasks;
using Failsafe.Player;
using Failsafe.Player.View;
using Failsafe.PlayerMovements;
using Failsafe.Scripts;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.MainMenuNew;
using Failsafe.UI.Terminal;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Transport
{
    // Lives on the fade canvas for one trip only. A regular load never starts a return ride.
    public sealed class TrainRideTransition : MonoBehaviour
    {
        private MainMenuScreens.LoadingPanel _loading;
        private PlayerControlBlocker _controls;
        private TrainController _train;

        internal static void Begin(TrainStation station, TrainController outbound, LifetimeScope scope,
            string id, float fadeSeconds)
        {
            var container = scope.Container;
            if (container.Resolve<IHealth>().IsDead || container.Resolve<IRunSessionCoordinator>().IsBusy)
                return;

            var controls = container.Resolve<PlayerControlBlocker>();
            if (controls.IsLockedBy(PlayerControlLockIds.TrainRide))
                return;

            ScreenFadeView fade = ScreenFadeView.Create();
            DontDestroyOnLoad(fade.gameObject);
            var transition = fade.gameObject.AddComponent<TrainRideTransition>();
            transition._train = outbound;
            transition.RunAsync(station, scope, id, fadeSeconds, fade).Forget();
        }

        private void Update() => _loading?.Tick();

        private void LockPlayer(IObjectResolver container)
        {
            _controls = container.Resolve<PlayerControlBlocker>();
            _controls.AddLock(PlayerControlLockIds.TrainRide, PlayerControlBlock.All);
        }

        private void OnDestroy()
        {
            if (_controls != null)
                _controls.RemoveLock(PlayerControlLockIds.TrainRide);
        }

        private static IRunSaveParticipant PlayerState(RunSaveParticipantRegistry registry) =>
            registry.Find(RunSaveParticipantIds.Player) ??
            throw new InvalidOperationException("Player save participant is unavailable.");

        private async UniTask RunAsync(TrainStation station, LifetimeScope scope,
            string id, float seconds, ScreenFadeView fade)
        {
            try
            {
                Scene source = station.gameObject.scene;
                string path = source.path;
                if (source.buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(source.buildIndex))
                    throw new InvalidOperationException($"Scene is missing from the build: {path}");

                ISceneLoader loader = scope.Container.Resolve<ISceneLoader>();
                // Leave movement and look available while the train pulls away.
                Vector3 platform = _train.transform.position;
                const float fadeDistance = 12f;
                while (_train != null && _train.isActiveAndEnabled &&
                       _train.State == TrainController.Phase.Departing &&
                       (_train.transform.position - platform).sqrMagnitude < fadeDistance * fadeDistance)
                    await UniTask.NextFrame();

                if (_train == null || !_train.isActiveAndEnabled || scope == null || station == null ||
                    scope.Container.Resolve<IHealth>().IsDead || scope.Container.Resolve<IRunSessionCoordinator>().IsBusy)
                    return;

                LockPlayer(scope.Container);
                var scaler = gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 0.5f;
                _loading = station.CreateLoadingPanel(transform);
                await fade.FadeTo(1f, seconds).ToUniTask();

                // Carry only the passenger. Leave the saved checkpoint and the new world's defaults intact.
                var registry = scope.Container.Resolve<RunSaveParticipantRegistry>();
                var snapshot = RunSaveFile.CreateNew();
                PlayerState(registry).Capture(snapshot.checkpoint);
                var inventory = registry.Find(RunSaveParticipantIds.Inventory);
                inventory?.Capture(snapshot.checkpoint);
                bool hasInventory = inventory != null;

                _loading.Show();
                await UniTask.NextFrame();
                await loader.LoadSceneAsync(source.name);
                // Player and inventory participants register during initialization of the new scene.
                await UniTask.NextFrame();
                Scene scene = SceneManager.GetActiveScene();
                if (scene.path != path)
                    return;

                TrainStation destination = TrainStation.FindDestination(id, scene);
                LifetimeScope next = LifetimeScope.Find<PlayerLifetimeScope>(scene);
                if (destination == null || next == null)
                    throw new InvalidOperationException("Missing return platform or player after train reload.");

                LockPlayer(next.Container);
                var restored = next.Container.Resolve<RunSaveParticipantRegistry>();
                var context = new RunLoadContext(snapshot);
                if (hasInventory)
                {
                    var target = restored.Find(RunSaveParticipantIds.Inventory) ??
                        throw new InvalidOperationException("Inventory save participant is unavailable.");
                    await target.RestoreAsync(snapshot.checkpoint, context);
                }

                TrainController train = destination.PrepareReturn(out Pose spawn);
                _train = train;
                snapshot.checkpoint.player.position = spawn.position;
                snapshot.checkpoint.player.rotation = spawn.rotation;
                await PlayerState(restored).RestoreAsync(snapshot.checkpoint, context);
                if (!train.BoardPassenger(next.Container.Resolve<PlayerView>().CharacterController))
                    throw new InvalidOperationException("The return spawn must be inside a passenger volume.");
                train.Arrive();
                if (train.State != TrainController.Phase.Arriving)
                    throw new InvalidOperationException("Return train did not start.");

                _loading.Root.SetActive(false);
                _controls.RemoveLock(PlayerControlLockIds.TrainRide);
                _controls = null;
                await fade.FadeTo(0f, seconds).ToUniTask();
                if (destination != null)
                    destination.NotifyRideCompleted();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                if (_train != null)
                    _train.ReleasePassenger();
                // A failed capture/load must not leave the passenger on the departing train.
                if (station != null && scope != null)
                {
                    var player = scope.GetComponent<CharacterController>();
                    if (player != null && player.enabled)
                    {
                        player.enabled = false;
                        player.transform.position = station.transform.position;
                        player.enabled = true;
                    }
                }
            }
            finally
            {
                if (this != null)
                    Destroy(gameObject);
            }
        }
    }
}
