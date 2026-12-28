
/// <summary>
/// Принудительное состояние
/// Состояние, которое задается снаружи машины состояний
/// </summary>
public abstract class BehaviorForcedState : BehaviorState
{
    /// <summary>
    /// Предыдущее состояние на момент переключения на это состояние
    /// </summary>
    protected BehaviorState PreviousState;
    internal BehaviorState ResumeState => PreviousState;
    public virtual int Priority => IsTerminal ? 100 : 0;

    // A repeat extends the remaining time without replaying Enter or changing the resume target.
    public virtual void RefreshDuration(float? duration) { }

    protected void ExtendUntil(float elapsed, float? duration)
    {
        if (!duration.HasValue)
            StateDuration = null;
        else if (StateDuration.HasValue)
            StateDuration = System.Math.Max(StateDuration.Value, elapsed + duration.Value);
    }

    /// <summary>
    /// Продолжительность состояния
    /// </summary>
    protected float? StateDuration;

    /// <summary>
    /// Вызывается в момент переключения на это состояние
    /// </summary>
    /// <param name="previousState">Предыдущее состояние на момент переключения на это состояние</param>
    public virtual void Enter(BehaviorState previousState, float? stateDuration)
    {
        PreviousState = previousState;
        StateDuration = stateDuration;
        Enter();
    }
}
