namespace Failsafe.Enemies.Modular
{
    /// <summary>
    /// Implemented by states that must run Exit() on Enemy.OnDisable() and Enter() on Enemy.OnEnable().
    /// </summary>
    public interface IEnemyPauseAwareState
    {
    }

    /// <summary>
    /// Implemented by states that override standard EnemyMovement rotation/locomotion (e.g. backward retreat).
    /// </summary>
    public interface IEnemyLocomotionOverride
    {
        bool SuppressStandardLocomotion { get; }
        bool IsRetreatingAnimation { get; }
    }

    /// <summary>
    /// Lightweight per-frame tick hook registered on Enemy by modular features (e.g. AwarenessMeter, TargetTracker).
    /// </summary>
    public interface IEnemyTickable
    {
        void Tick();
    }
}
