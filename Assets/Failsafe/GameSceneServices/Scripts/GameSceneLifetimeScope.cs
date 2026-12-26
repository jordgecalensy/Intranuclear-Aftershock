using Failsafe.Enemies.Nemesis;
using Failsafe.GameSceneServices.SpawnSystem;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.SaveSystem;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Failsafe.GameSceneServices
{
    /// <summary>
    /// Регистрация сервисов и компонентов игровой сцены, общих для объектов на сцене или не привязанных к конкретному объекту.
    /// Дочерний скоуп к Failsafe.Scripts.DependencyInjection.RootLifetimeScope.
    /// </summary>
    public class GameSceneLifetimeScope : LifetimeScope
    {
        [SerializeField]
        private EnemySpawnSystemBuilder _enemySpawnSystemBuilder;
        [SerializeField]
        private StatusReactionProfile _statusReactionProfile;
        [SerializeField]
        private GameplayEffectCatalog _gameplayEffectCatalog;

        protected override void Configure(IContainerBuilder builder)
        {
            builder.Register<EnemyRuntimeRegistry>(Lifetime.Scoped)
                .AsSelf();

            builder.Register<CombatThreatRegistry>(Lifetime.Scoped)
                .AsSelf();

            NemesisDirector nemesisDirector = FindFirstObjectByType<NemesisDirector>(FindObjectsInactive.Include);
            if (nemesisDirector != null)
            {
                builder.RegisterInstance(nemesisDirector);
                builder.RegisterBuildCallback(resolver =>
                {
                    CombatThreatRegistry threatRegistry = resolver.Resolve<CombatThreatRegistry>();
                    RunSaveParticipantRegistry saveRegistry = null;
                    try { saveRegistry = resolver.Resolve<RunSaveParticipantRegistry>(); }
                    catch { saveRegistry = null; }
                    nemesisDirector.BindServices(threatRegistry, saveRegistry);
                });
            }

            builder.RegisterComponent(_enemySpawnSystemBuilder);

            builder.RegisterComponentInHierarchy<SignalManager>();

            builder.RegisterEntryPoint<PlacedEnemyRegistrationService>(Lifetime.Scoped);

            builder.RegisterEntryPoint<EnemySpawnSystem>()
                .As<IEnemySpawnSystem>()
                .AsSelf();

            builder.Register<RunPersistentObjectRegistry>(Lifetime.Singleton)
                .AsSelf();

            builder.RegisterEntryPoint<WorldRunSaveParticipant>(Lifetime.Singleton);
            builder.RegisterEntryPoint<EnemyRunSaveParticipant>(Lifetime.Singleton);

            builder.RegisterInstance(_statusReactionProfile);

            GameplayEffectCatalog gameplayEffectCatalog =
                _gameplayEffectCatalog != null
                    ? _gameplayEffectCatalog
                    : Resources.Load<GameplayEffectCatalog>("GameplayEffectCatalog");

            if (gameplayEffectCatalog != null)
                builder.RegisterInstance(gameplayEffectCatalog);
            else
                Debug.LogError("[GameSceneLifetimeScope] GameplayEffectCatalog is not configured.", this);

            builder.Register<StatusReactionService>(Lifetime.Scoped)
                .As<IStatusReactionService>()
                .AsSelf();

            // Один экземпляр для сцены, включая дочерние скоупы игрока и врагов.
            builder.RegisterEntryPoint<EffectApplicationService>(Lifetime.Singleton)
                .As<IEffectApplicationService>()
                .As<IEffectPresentationSource>()
                .AsSelf();
            
            builder.RegisterEntryPoint<EarthquakeEnvironmentController>().AsSelf();
        }
    }
}
