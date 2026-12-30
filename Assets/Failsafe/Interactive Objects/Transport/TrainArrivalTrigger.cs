using Failsafe.Player;
using UnityEngine;

namespace Failsafe.Transport
{
    [RequireComponent(typeof(BoxCollider))]
    [DisallowMultipleComponent]
    public sealed class TrainArrivalTrigger : MonoBehaviour
    {
        [SerializeField] private TrainStation _station;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (isActiveAndEnabled && _station != null &&
                other.GetComponentInParent<PlayerLifetimeScope>() != null)
                _station.CallArrival();
        }
    }
}
