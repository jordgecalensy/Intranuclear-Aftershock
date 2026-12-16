using Failsafe.Items;
using Failsafe.Chests;
using Failsafe.Player.Model;
using Failsafe.Inventory.Integration;
using Failsafe.Player.Scripts;
using Failsafe.Player.Scripts.Interaction;
using Failsafe.Player.UI;
using Failsafe.Player.View;
using Failsafe.PlayerMovements;
using Failsafe.PlayerMovements.Controllers;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.Damage.Implementation;
using Failsafe.Scripts.Damage.Providers;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Player
{
    public class PlayerLifetimeScope : LifetimeScope
    {
        [SerializeReference] private PlayerModelParameters _playerModelParameters;
        [SerializeReference] private PlayerMovementParameters _playerMovementParameters;
        [SerializeReference] private PlayerNoiseParameters _playerNoiseParameters;

        [SerializeField] private ScriptableObject[] _playerItemsData;
        [SerializeField] private PlayerView _playerView;
        [SerializeField] private InputActionAsset _inputActionAsset;
        [SerializeField] private DamageableComponent _damageable;
        [SerializeField] private Camera _playerCam;
        [SerializeField] private TMP_FontAsset _pauseMenuFont;

        [Header("Combat")]
        [SerializeField] private WeaponController _weaponController;

        protected override void Configure(IContainerBuilder builder)
        {
            var runtimeParameters = new PlayerRuntimeParameters(_playerModelParameters);

            builder.RegisterInstance(_playerModelParameters);
            builder.RegisterInstance(_playerMovementParameters);
            builder.RegisterInstance(_playerNoiseParameters);
            builder.RegisterInstance(runtimeParameters);

            builder.RegisterComponent(_playerView);
            builder.RegisterComponent(_damageable);
            builder.RegisterComponent(_inputActionAsset);

            if (_weaponController == null && _playerView != null)
                _weaponController = _playerView.GetComponent<WeaponController>();

            if (_weaponController != null)
                builder.RegisterComponent(_weaponController);
            else
                Debug.LogError("[PlayerLifetimeScope] WeaponController не назначен и не найден на PlayerView!");

            CharacterController characterController = _playerView != null
                ? _playerView.CharacterController
                : null;

            if (characterController == null)
                Debug.LogError("[PlayerLifetimeScope] PlayerView.CharacterController не задан.");

            builder.RegisterInstance(characterController);

            Camera camera = _playerView != null && _playerView.PlayerCamera != null
                ? _playerView.PlayerCamera.GetComponent<Camera>()
                : _playerCam;

            builder.RegisterInstance(camera);

            builder.Register<InputHandler>(Lifetime.Scoped);
            RegisterInventory(builder);

            builder.Register<PlayerHealth>(Lifetime.Singleton)
                .As<IHealth>()
                .As<IRestorableHealth>()
                .AsSelf()
                .WithParameter(runtimeParameters.MaxHealth);

            builder.Register<PlayerStamina>(Lifetime.Singleton)
                .As<IStamina>()
                .As<IRestorableStamina>()
                .AsSelf();

            builder.Register<FlatDamageProvider>(Lifetime.Scoped)
                .WithParameter(gameObject)
                .As<IDamageProvider>();

            builder.Register<DamageInfoProvider>(Lifetime.Scoped)
                .As<IDamageProvider>();

            builder.Register<DamageService>(Lifetime.Scoped)
                .As<IDamageService>()
                .AsSelf();

            builder.RegisterEntryPoint<PlayerDamageable>(Lifetime.Scoped);

            builder.RegisterEntryPoint<PlayerStaminaController>(Lifetime.Scoped)
                .AsSelf();

            builder.RegisterEntryPoint<PlayerHealthRegenerationController>(Lifetime.Scoped);

            builder.RegisterEntryPoint<PlayerController>(Lifetime.Scoped)
                .AsSelf();

            builder.Register<PlayerHandsContainer>(Lifetime.Scoped);

            builder.RegisterEntryPoint<PlayerHandsSystem>(Lifetime.Scoped)
                .AsSelf();

            builder.RegisterEntryPoint<PlayerAnimationController>(Lifetime.Scoped);

            builder.Register<PlayerCameraPoseOverride>(Lifetime.Scoped);
            builder.RegisterEntryPoint<PlayerCameraController>(Lifetime.Scoped);

            builder.RegisterComponentInHierarchy<PlayerUIController>();

            PlayerEffectHudView effectHudView =
                GetComponentInChildren<PlayerEffectHudView>(true);

            if (effectHudView != null)
            {
                builder.RegisterComponent(effectHudView);
                builder.RegisterEntryPoint<PlayerEffectHudPresenter>();
            }

            builder.RegisterComponentInHierarchy<PlayerCrosshairRaycaster>();
            builder.RegisterComponentInHierarchy<PhysicsInteraction>();

            builder.RegisterEntryPoint<PlayerUIPresenter>();
            
            builder.RegisterComponentInHierarchy<PlayerControlBlocker>();
            builder.RegisterComponentInHierarchy<global::CursorLock>();

            var screen = GetComponentInChildren<PlayerScreenScript>(true);
            if (screen == null)
                screen = gameObject.AddComponent<PlayerScreenScript>();
            builder.RegisterComponent(screen);

            builder.Register<PlayerMovementController>(Lifetime.Scoped);
            builder.Register<AcquiredPlayerPerks>(Lifetime.Scoped);

            builder.RegisterEntryPoint<PlayerRunSaveParticipant>(Lifetime.Singleton);
            builder.RegisterEntryPoint<PlayerRunTerminationHandler>(Lifetime.Scoped);

            DeathScreenView deathScreenView =
                GetComponentInChildren<DeathScreenView>(true);

            if (deathScreenView != null)
            {
                builder.RegisterComponent(deathScreenView);
                builder.RegisterEntryPoint<DeathScreenPresenter>(Lifetime.Scoped);
            }
            else
            {
                RunSaveLog.Warning(
                    RunSaveLog.DeathScreen,
                    $"{nameof(DeathScreenView)} is not configured on the player prefab. " +
                    "The run will still end on death, but the death screen will not be shown.",
                    this);
            }

            builder.RegisterEntryPoint<PlayerRunCheckpointSafetyPolicy>(Lifetime.Scoped)
                .As<IRunCheckpointSafetyPolicy>()
                .AsSelf();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            builder.RegisterEntryPoint<RunSaveDebugHotkey>(Lifetime.Scoped);
#endif

            builder.RegisterEntryPoint<RunAutosaveController>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<PauseMenuPresenter>(Lifetime.Scoped)
                .WithParameter(transform)
                .WithParameter(_pauseMenuFont);

            builder.RegisterEntryPoint<SelectedEngineerPerkApplier>(Lifetime.Scoped);

            builder.Register<PlayerNoiseSignal>(Lifetime.Scoped)
                .WithParameter(transform);

            builder.RegisterEntryPoint<PlayerSignalConnector>(Lifetime.Scoped);
            
            RegisterItems(builder);
        }

        private void RegisterInventory(IContainerBuilder builder)
        {
            InventoryRuntimeController inventoryRuntime =
                GetComponentInChildren<InventoryRuntimeController>(true);
            InventoryInputController3D inventoryInput =
                GetComponentInChildren<InventoryInputController3D>(true);
            InventoryItemContextMenuController3D itemContextMenu =
                GetComponentInChildren<
                    InventoryItemContextMenuController3D>(true);

            if (inventoryRuntime == null || inventoryInput == null)
            {
                builder.Register<
                        PassthroughInventoryHeldItemLifecycleService>(
                        Lifetime.Scoped)
                    .As<IInventoryHeldItemLifecycle>();

                return;
            }

            builder.RegisterComponent(inventoryRuntime);
            builder.RegisterComponent(inventoryInput);

            if (itemContextMenu != null)
                builder.RegisterComponent(itemContextMenu);

            builder.Register<InventoryHeldItemLifecycleService>(
                    Lifetime.Scoped)
                .As<IInventoryHeldItemLifecycle>();
            builder.RegisterEntryPoint<InventoryQuickSlotEquipService>(
                    Lifetime.Singleton)
                .AsSelf();
            builder.Register<ChestTransferService>(Lifetime.Scoped);
            builder.Register<ChestInteractionSession>(Lifetime.Scoped);
            builder.RegisterEntryPoint<SelectedEngineerStartingItemGranter>(
                Lifetime.Scoped);
            builder.RegisterEntryPoint<InventoryRunSaveParticipant>(
                Lifetime.Singleton);
        }

        private void RegisterItems(IContainerBuilder builder)
        {
            foreach (ScriptableObject itemData in _playerItemsData)
                builder.RegisterInstance(itemData).As(itemData.GetType());

            builder.Register<GunUsable>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<StasisGun>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<EmpGrenade>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<FragGrenade>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<FireGrenade>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<StasisGrenade>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<ScanGrenade>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<Card>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<Circular>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

            builder.Register<Wrench>(Lifetime.Scoped)
                .AsImplementedInterfaces()
                .AsSelf();

        }
    }

    public class PlayerSignalConnector : IStartable
    {
        private readonly PlayerNoiseSignal _noiseSignal;
        private readonly PlayerMovementController _movementController;

        public PlayerSignalConnector(
            PlayerNoiseSignal noiseSignal,
            PlayerMovementController movementController)
        {
            _noiseSignal = noiseSignal;
            _movementController = movementController;
        }

        public void Start()
        {
            _movementController.SetPlayerNoiseSignal(_noiseSignal);

            if (SignalManager.Instance != null)
                SignalManager.Instance.PlayerNoiseChanel.AddConstant(_noiseSignal);
            else
                Debug.LogError("CRITICAL: SignalManager не найден на сцене. Проверьте, что он добавлен и активен.");
        }
    }
}
