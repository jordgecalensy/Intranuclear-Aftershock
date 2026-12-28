using UnityEngine;

namespace Failsafe.Scripts.EffectSystem.Targets
{
    // A held stasis effect and a timed shutdown can expire independently.
    public interface IStasisLock
    {
        void SetStasisLock(bool held);
    }

    public interface IEmpSource { }

    /// <summary>
    /// Any AI agent that can be temporarily disabled (e.g. by StunEffect or Stasisable).
    /// </summary>
    public interface IDisableableAgent
    {
        void DisableAgent(float? duration = null);
    }

    /// <summary>
    /// Any agent or device reacting to an EMP detonation.
    /// </summary>
    public interface IEmpTarget
    {
        void OnEmpHit(Vector3 impactDirection, float duration);
    }

    /// <summary>
    /// Any agent or optical sensor reacting to a flashbang detonation within radius.
    /// </summary>
    public interface IFlashbangTarget
    {
        void OnFlashbangDetonated(Vector3 origin, float radius, float duration);
    }
}
