/// <summary>
/// Стандартное поведение (обычно Idle).
/// Гарантирует остановку двигателя.
/// </summary>
public class DefaultState : BehaviorState
{
    private readonly EnemyMovement _movement;

    public DefaultState(EnemyMovement movement) => _movement = movement;

    public override void Enter()
    {
        base.Enter();
        // Гарантируем, что физика остановлена
        if (_movement != null) 
            _movement.Stop();
            
        global::Failsafe.Debugging.GameplayLog.Trace("Enter DefaultState");
    }
}