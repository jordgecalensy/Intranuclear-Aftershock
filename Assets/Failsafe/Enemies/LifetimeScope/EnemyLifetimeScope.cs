using Failsafe.Player.Model;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.Damage.Implementation;
using Failsafe.Scripts.Damage.Providers;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.Modifiebles;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Enemies
{
    public class EnemyLifetimeScope : LifetimeScope
    {
        private IEnemyArchetypeMetadata _archetypeMetadata;
        private DamageableComponent _damageable;

        protected override void Configure(IContainerBuilder builder)
        {
            Enemy enemy = GetComponent<Enemy>();

            if (enemy == null)
            {
                Debug.LogError("[EnemyLifetimeScope] Enemy component не найден.", this);
                return;
            }

            _archetypeMetadata = enemy.ArchetypeMetadata;
            _damageable = GetComponent<DamageableComponent>();

            if (_archetypeMetadata == null)
            {
                Debug.LogError("[EnemyLifetimeScope] Конфиг врага не найден.", this);
                return;
            }

            if (_damageable == null)
                Debug.LogError("[EnemyLifetimeScope] DamageableComponent не найден.", this);

            builder.RegisterComponent(_damageable);
            builder.RegisterInstance(_archetypeMetadata);
            if (enemy.EnemyConfig != null)
                builder.RegisterInstance(enemy.EnemyConfig);

            builder.Register<IHealth, PlayerHealth>(Lifetime.Singleton)
                .AsSelf()
                .WithParameter(
                    new ModifiableField<float>(_archetypeMetadata.MaxHealth));

            builder.Register<FlatDamageProvider>(Lifetime.Scoped)
                .WithParameter(gameObject)
                .As<IDamageProvider>();

            builder.Register<DamageInfoProvider>(Lifetime.Scoped)
                .As<IDamageProvider>();

            builder.Register<DamageService>(Lifetime.Scoped)
                .As<IDamageService>()
                .AsSelf();

            builder.RegisterEntryPoint<PlayerDamageable>(Lifetime.Scoped);
        }
    }
}
