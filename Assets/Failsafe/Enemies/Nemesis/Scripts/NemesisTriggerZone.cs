using Failsafe.Player.View;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Level-design trigger zone or terminal interaction hook for spawning Nemesis recon visits.
    /// Can fire automatically via OnTriggerEnter (for corridor / room checkpoints) or manually
    /// via UnityEvent calling TriggerNemesisInterest() on interactive terminals / switches.
    /// </summary>
    public sealed class NemesisTriggerZone : MonoBehaviour
    {
        [SerializeField] private NemesisDirector _directorOverride;
        [SerializeField] private bool _triggerOnPlayerEnter = true;
        [SerializeField] private bool _oneShotPerRun = false;

        private bool _consumed;

        private void OnTriggerEnter(Collider other)
        {
            if (!_triggerOnPlayerEnter || _consumed || other == null)
                return;

            if (other.GetComponentInParent<PlayerView>() == null && !other.CompareTag("Player"))
                return;

            TriggerNemesisInterest();
        }

        /// <summary>
        /// Public hook for interactive terminals / puzzle consoles / UnityEvents.
        /// </summary>
        public bool TriggerNemesisInterest()
        {
            if (_consumed)
                return false;

            NemesisDirector director = _directorOverride != null ? _directorOverride : NemesisDirector.Instance;
            if (director == null)
                return false;

            bool spawned = director.TryTriggerReconFromZone(transform.position);
            if (spawned && _oneShotPerRun)
                _consumed = true;

            return spawned;
        }

        public void ResetZone() => _consumed = false;
    }
}
