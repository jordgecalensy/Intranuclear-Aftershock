using System;
using Failsafe.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.Events;

namespace Failsafe.Scripts.World
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RunPersistentObject))]
    public sealed class ObjectDeactivator : MonoBehaviour, IRunPersistentStateProvider
    {
        [Tooltip("Objects to deactivate once. Each target requires RunPersistentObject to save its active state.")]
        [SerializeField] private GameObject[] _targets = Array.Empty<GameObject>();

        [Tooltip("Invoked only on the first successful deactivation, never when loading a save.")]
        [SerializeField] private UnityEvent _onDeactivated = new UnityEvent();

        [SerializeField, HideInInspector] private bool _hasDeactivated;

        public bool HasDeactivated => _hasDeactivated;
        public string StateTypeId => "object-deactivator";
        public int StateVersion => 1;

        // Presentation updates on both gameplay changes and save restoration.
        public event Action StateChanged;

        // Void entry point for Inspector events and manual Play Mode checks.
        [ContextMenu("Deactivate (Play Mode)")]
        public void Deactivate()
        {
            if (Application.isPlaying)
                TryDeactivate();
        }

        public bool TryDeactivate()
        {
            if (_hasDeactivated)
                return false;

            if (_targets == null || _targets.Length == 0)
            {
                Debug.LogWarning("ObjectDeactivator has no assigned targets.", this);
                return false;
            }

            // Validate every target before changing any of them.
            foreach (GameObject target in _targets)
            {
                if (target == null)
                {
                    Debug.LogWarning("ObjectDeactivator contains a missing target.", this);
                    return false;
                }

                if (!target.TryGetComponent<RunPersistentObject>(out _))
                {
                    Debug.LogWarning(
                        $"ObjectDeactivator target '{target.name}' requires RunPersistentObject.",
                        this);
                    return false;
                }
            }

            // Set before callbacks: disabling a target or invoking an event can re-enter.
            _hasDeactivated = true;

            foreach (GameObject target in _targets)
            {
                if (target != null)
                    target.SetActive(false);
            }

            StateChanged?.Invoke();
            _onDeactivated?.Invoke();
            return true;
        }

        public string CapturePersistentState()
        {
            return _hasDeactivated.ToString();
        }

        public void RestorePersistentState(string serializedState, int stateVersion)
        {
            if (stateVersion != StateVersion)
            {
                throw new InvalidOperationException(
                    $"ObjectDeactivator state version {stateVersion} is not supported.");
            }

            if (!bool.TryParse(serializedState, out bool hasDeactivated))
                throw new InvalidOperationException("Saved ObjectDeactivator state is invalid.");

            // Target active states are restored by their RunPersistentObject components.
            // Do not call Deactivate here: loading must not replay gameplay events.
            if (_hasDeactivated != hasDeactivated)
            {
                _hasDeactivated = hasDeactivated;
                StateChanged?.Invoke();
            }
        }
    }
}
