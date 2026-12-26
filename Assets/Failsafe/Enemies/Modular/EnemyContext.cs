using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.Health;
using UnityEngine;
using UnityEngine.AI;

namespace Failsafe.Enemies.Modular
{
    /// <summary>
    /// Shared per-instance enemy component references and typed narrow runtime services.
    /// Created once per Enemy instance; holds no serialized config state.
    /// </summary>
    public sealed class EnemyContext
    {
        private readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();
        private readonly List<IEnemyTickable> _tickables = new List<IEnemyTickable>();
        private readonly List<Action> _cleanupActions = new List<Action>();

        public Enemy Owner { get; }
        public Transform Transform { get; }
        public Animator Animator { get; }
        public EnemyAnimator EnemyAnimator { get; }
        public NavMeshAgent NavMeshAgent { get; }
        public Rigidbody Rigidbody { get; }
        public WeaponController WeaponController { get; }
        public EnemyMovement Movement { get; }
        public EnemyNavMeshActions NavMeshActions { get; }
        public EnemyMovePatterns MovePatterns { get; }
        public EnemyGetData RoomData { get; }
        public EnemyMemory Memory { get; }
        public TargetTracker TargetTracker { get; }
        public EnemyLinkTraverser LinkTraverser { get; }
        public EnemyAudioManagerBase AudioManager { get; }
        public Sensor[] Sensors { get; }
        public Transform[] ManualPatrolPoints { get; }
        public WeakPoint StunWeakPoint { get; }
        public IHealth Health { get; }
        public IEnemyArchetypeMetadata ArchetypeMetadata { get; }

        public IReadOnlyList<IEnemyTickable> Tickables => _tickables;

        public EnemyContext(
            Enemy owner,
            Animator animator,
            EnemyAnimator enemyAnimator,
            NavMeshAgent navMeshAgent,
            Rigidbody rigidbody,
            WeaponController weaponController,
            EnemyMovement movement,
            EnemyNavMeshActions navMeshActions,
            EnemyMovePatterns movePatterns,
            EnemyGetData roomData,
            EnemyMemory memory,
            TargetTracker targetTracker,
            EnemyLinkTraverser linkTraverser,
            EnemyAudioManagerBase audioManager,
            Sensor[] sensors,
            Transform[] manualPatrolPoints,
            WeakPoint stunWeakPoint,
            IHealth health,
            IEnemyArchetypeMetadata archetypeMetadata)
        {
            Owner = owner;
            Transform = owner != null ? owner.transform : null;
            Animator = animator;
            EnemyAnimator = enemyAnimator;
            NavMeshAgent = navMeshAgent;
            Rigidbody = rigidbody;
            WeaponController = weaponController;
            Movement = movement;
            NavMeshActions = navMeshActions;
            MovePatterns = movePatterns;
            RoomData = roomData;
            Memory = memory;
            TargetTracker = targetTracker;
            LinkTraverser = linkTraverser;
            AudioManager = audioManager;
            Sensors = sensors ?? Array.Empty<Sensor>();
            ManualPatrolPoints = manualPatrolPoints;
            StunWeakPoint = stunWeakPoint;
            Health = health;
            ArchetypeMetadata = archetypeMetadata;
        }

        public void RegisterService<T>(T service) where T : class
        {
            if (service == null)
                throw new ArgumentNullException(nameof(service));

            _services[typeof(T)] = service;
        }

        public bool TryGetService<T>(out T service) where T : class
        {
            if (_services.TryGetValue(typeof(T), out object raw) && raw is T typed)
            {
                service = typed;
                return true;
            }

            service = null;
            return false;
        }

        public T GetService<T>() where T : class
        {
            if (TryGetService(out T service))
                return service;

            throw new InvalidOperationException(
                $"Required enemy service '{typeof(T).Name}' is not registered in {nameof(EnemyContext)}.");
        }

        public void RegisterTickable(IEnemyTickable tickable)
        {
            if (tickable != null && !_tickables.Contains(tickable))
                _tickables.Add(tickable);
        }

        public void RegisterCleanup(Action cleanup)
        {
            if (cleanup != null)
                _cleanupActions.Add(cleanup);
        }

        public void Dispose()
        {
            for (int i = _cleanupActions.Count - 1; i >= 0; i--)
                _cleanupActions[i]?.Invoke();

            _cleanupActions.Clear();
            _tickables.Clear();
            _services.Clear();
        }
    }
}
