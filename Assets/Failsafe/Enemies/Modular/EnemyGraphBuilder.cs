using System;
using System.Collections.Generic;

namespace Failsafe.Enemies.Modular
{
    public enum EnemyStateSlot
    {
        Default,
        Patrol,
        InvestigateIntel,
        Check,
        Alert,
        Chase,
        PrimaryAttack,
        Search
    }

    public sealed class EnemyBuiltGraph
    {
        public BehaviorStateMachine StateMachine { get; }
        public HashSet<BehaviorState> EngagedStates { get; }

        public EnemyBuiltGraph(BehaviorStateMachine stateMachine, HashSet<BehaviorState> engagedStates)
        {
            StateMachine = stateMachine;
            EngagedStates = engagedStates;
        }

        public bool IsEngaged(BehaviorState state) => state != null && EngagedStates.Contains(state);
    }

    /// <summary>
    /// Focused builder responsible strictly for assembling the enemy FSM graph
    /// (state slots, priority transitions, forced states, and dependency checks).
    /// Lives only during initialization.
    /// </summary>
    public sealed class EnemyGraphBuilder
    {
        private readonly Dictionary<EnemyStateSlot, BehaviorState> _slots = new Dictionary<EnemyStateSlot, BehaviorState>();
        private readonly HashSet<BehaviorState> _registeredStates = new HashSet<BehaviorState>();
        private readonly List<BehaviorForcedState> _forcedStates = new List<BehaviorForcedState>();
        private readonly HashSet<BehaviorState> _engagedStates = new HashSet<BehaviorState>();

        public static EnemyBuiltGraph BuildFor(EnemyContext context)
        {
            var archetype = context.Archetype;
            var graph = new EnemyGraphBuilder();
            graph.RegisterSlot(EnemyStateSlot.Default, new DefaultState(context.Movement));
            graph.RegisterForcedState(new DisabledState(context.Animator, context.Movement));
            graph.RegisterForcedState(new StunnedState(context.EnemyAnimator, context.Movement, context.Transform));
            graph.RegisterForcedState(new EnemyDeathState(context.EnemyAnimator, context.Movement, context.Animator, archetype));
            foreach (var module in archetype.GetOrderedModules())
                module.Install(graph, context);

            return graph.Build();
        }

        public void RegisterSlot(EnemyStateSlot slot, BehaviorState state, bool markEngaged = false)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            if (_slots.ContainsKey(slot))
                throw new InvalidOperationException($"Enemy state slot {slot} is already registered.");
            _slots[slot] = state;
            RegisterState(state, markEngaged);
        }

        public void RegisterState(BehaviorState state, bool markEngaged = false)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            _registeredStates.Add(state);
            if (markEngaged)
                _engagedStates.Add(state);
        }

        public void RegisterForcedState(BehaviorForcedState state)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            if (!_forcedStates.Contains(state))
                _forcedStates.Add(state);
        }

        public bool TryGetSlot(EnemyStateSlot slot, out BehaviorState state) => _slots.TryGetValue(slot, out state);

        public BehaviorState RequireSlot(EnemyStateSlot slot, string requesterName)
        {
            if (_slots.TryGetValue(slot, out BehaviorState state))
                return state;

            throw new InvalidOperationException(
                $"Module '{requesterName}' requires state slot '{slot}', which has not been registered.");
        }

        public void AddTransition(
            BehaviorState from,
            BehaviorState to,
            Func<bool> condition,
            int priority = 0,
            Action onTransition = null)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            if (condition == null) throw new ArgumentNullException(nameof(condition));

            from.AddTransition(to, condition, onTransition, priority);
        }

        public void AddTransition(
            EnemyStateSlot fromSlot,
            BehaviorState to,
            Func<bool> condition,
            int priority = 0,
            Action onTransition = null)
        {
            if (TryGetSlot(fromSlot, out BehaviorState from))
                from.AddTransition(to, condition, onTransition, priority);
        }

        private EnemyBuiltGraph Build()
        {
            var initial = RequireSlot(EnemyStateSlot.Default, nameof(EnemyGraphBuilder));
            var machine = new BehaviorStateMachine(initial, _forcedStates);
            _registeredStates.ExceptWith(machine.States);
            foreach (var state in _registeredStates)
                throw new InvalidOperationException($"Unreachable enemy state: {state.GetType().Name}.");

            return new EnemyBuiltGraph(machine, _engagedStates);
        }
    }
}
