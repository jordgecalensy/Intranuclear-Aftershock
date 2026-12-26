using System;
using System.Collections.Generic;

namespace Failsafe.Enemies.Modular
{
    public enum EnemyStateSlot
    {
        Default,
        Patrol,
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
        private readonly Dictionary<Type, BehaviorState> _statesByType = new Dictionary<Type, BehaviorState>();
        private readonly List<BehaviorForcedState> _forcedStates = new List<BehaviorForcedState>();
        private readonly HashSet<BehaviorState> _engagedStates = new HashSet<BehaviorState>();
        private BehaviorState _initialState;

        public void SetInitialState(BehaviorState state)
        {
            _initialState = state ?? throw new ArgumentNullException(nameof(state));
            RegisterStateByType(state);
        }

        public void RegisterSlot(EnemyStateSlot slot, BehaviorState state, bool markEngaged = false)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            _slots[slot] = state;
            RegisterStateByType(state);
            if (markEngaged)
                _engagedStates.Add(state);
        }

        public void RegisterState(BehaviorState state, bool markEngaged = false)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            RegisterStateByType(state);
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

        public bool TryGetState<T>(out T state) where T : BehaviorState
        {
            if (_statesByType.TryGetValue(typeof(T), out BehaviorState raw) && raw is T typed)
            {
                state = typed;
                return true;
            }

            state = null;
            return false;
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

        public EnemyBuiltGraph Build()
        {
            BehaviorState initial = _initialState;
            if (initial == null && !_slots.TryGetValue(EnemyStateSlot.Default, out initial))
            {
                throw new InvalidOperationException(
                    $"{nameof(EnemyGraphBuilder)} cannot build a state machine without an initial or Default state.");
            }

            var machine = new BehaviorStateMachine(initial, new List<BehaviorForcedState>(_forcedStates));
            return new EnemyBuiltGraph(machine, new HashSet<BehaviorState>(_engagedStates));
        }

        private void RegisterStateByType(BehaviorState state)
        {
            _statesByType[state.GetType()] = state;
        }
    }
}
