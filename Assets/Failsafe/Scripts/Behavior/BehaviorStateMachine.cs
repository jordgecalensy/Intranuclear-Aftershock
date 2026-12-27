using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class BehaviorStateMachine
{
    private BehaviorState _currentState;
    public BehaviorState CurrentState => _currentState;
    private List<BehaviorState> _states = new List<BehaviorState>();
    private List<BehaviorForcedState> _forcedStates;
    public IReadOnlyList<BehaviorState> States => _states;
    public IReadOnlyList<BehaviorForcedState> ForcedStates => _forcedStates;

    /// <summary>
    /// Конструктор машины состояний.
    /// </summary>
    /// <param name="initState">Начальное состояние</param>
    /// <param name="forcedStates">Список принудительных состояний</param>
    public BehaviorStateMachine(BehaviorState initState, List<BehaviorForcedState> forcedStates = null)
    {
        _forcedStates = forcedStates ?? new List<BehaviorForcedState>();
        SetInitState(initState);
    }

    /// <summary>
    /// Конструктор машины состояний.
    /// </summary>
    /// <remarks>
    /// После создания нужно обязательно вызвать метод <see cref="SetInitState"/>
    /// </remarks>
    /// <param name="forcedStates">Список принудительных состояний</param>
    public BehaviorStateMachine(List<BehaviorForcedState> forcedStates = null)
    {
        _forcedStates = forcedStates ?? new List<BehaviorForcedState>();
    }

    /// <summary>
    /// Задать начальное состояние машины
    /// </summary>
    /// <param name="initState"></param>
    public void SetInitState(BehaviorState initState)
    {
        if (initState == null) throw new System.ArgumentNullException(nameof(initState));
        Reset();
        _currentState = initState;
        _currentState.Enter();
        CacheAllStates();
    }

    /// <summary>
    /// Получить Состояние машины
    /// </summary>
    /// <typeparam name="T">Тип состояния</typeparam>
    /// <returns>null если состояния типа <see cref="T"/> не найдено</returns>
    public T GetState<T>() where T : BehaviorState
    {
        return _states.FirstOrDefault(x => x.GetType() == typeof(T)) as T;
    }

    /// <summary>
    /// Получить Forced Состояние машины
    /// </summary>
    /// <typeparam name="T">Тип состояния</typeparam>
    /// <returns>null если состояния типа <see cref="T"/> не найдено</returns>
    public T GetForcedState<T>() where T : BehaviorState
    {
        return _forcedStates.FirstOrDefault(x => x.GetType() == typeof(T)) as T;
    }

    /// <summary>
    /// Вызывать в методе MonoBehaviour.Update
    /// </summary>
    public void Update()
    {
        var current = _currentState;
        if (current == null) return;
        current.Update();
        if (current != _currentState) return;
        var transition = current.DecideTransition();
        if (transition == null || current != _currentState) return;

        var nextState = transition.Next;
        if (nextState != _currentState)
        {
            _currentState.Exit();
            _currentState = nextState;
            _currentState.Enter();
            transition.ActionOnStateChange?.Invoke();
        }
    }

    /// <summary>
    /// Вызывать в методе MonoBehaviour.FixedUpdate
    /// </summary>
    public void FixedUpdate()
    {
        _currentState?.FixedUpdate();
    }

    /// <summary>
    /// Переключение на принудительное состояние
    /// </summary>
    public void ForseChangeState<T>(float? duration = null) where T : BehaviorForcedState
    {
        var next = GetForcedState<T>();
        if (next == null || _currentState == null || _currentState.IsTerminal) return;
        if (next == _currentState)
        {
            next.RefreshDuration(duration);
            return;
        }

        // Interruptions always resume ordinary behaviour. Never chain forced states to one another.
        var active = _currentState as BehaviorForcedState;
        if (active != null && !next.IsTerminal && active.Priority > next.Priority) return;
        var resume = active == null ? _currentState : active.ResumeState;
        _currentState.Exit();
        _currentState = next;
        next.Enter(resume, duration);
    }

    /// <summary>
    /// QA/Debug helper: forces transition directly to any state in this state machine.
    /// </summary>
    public bool TryDebugForceState(BehaviorState targetState, float? forcedDuration = null)
    {
        if (targetState == null)
            return false;

        if (targetState == _currentState)
            return true;

        var prevState = _currentState;
        prevState?.Exit();
        _currentState = targetState;
        if (targetState is BehaviorForcedState forced)
            forced.Enter(prevState is BehaviorForcedState interrupted ? interrupted.ResumeState : prevState, forcedDuration);
        else
            targetState.Enter();

        return true;
    }

    public void Reset()
    {
        var previous = _currentState;
        _currentState = null;
        _states.Clear();
        previous?.Exit();
    }

    private void CacheAllStates()
    {
        var currentState = _currentState;
        _states.Add(currentState);
        AddChildStates(currentState);
    }

    private void AddChildStates(BehaviorState state)
    {
        foreach (var nextState in state.NextStates())
        {
            if (_states.Contains(nextState)) continue;
            _states.Add(nextState);
            AddChildStates(nextState);
        }
    }
}