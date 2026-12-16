using System;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.Events;

namespace Failsafe.Implants
{
    [DisallowMultipleComponent, RequireComponent(typeof(RunPersistentObject))]
    public sealed class ImplantStation : MonoBehaviour, IRunPersistentStateProvider
    {
        [SerializeField] private PerkDefinition[] _choices;
        [Tooltip("Connect the curator's dialogue here. Only invoked for a live installation.")]
        [SerializeField] private UnityEvent _onInstalled = new();

        private State _state = new();
        public event Action StateChanged;
        public bool Initiated => _state.initiated;
        public bool Installed => _state.installed;
        public PerkDefinition SelectedPerk => Array.Find(_choices ?? Array.Empty<PerkDefinition>(),
            p => p != null && p.Id == _state.perkId);
        public string StateTypeId => "implant-station";
        public int StateVersion => 1;

        public PerkDefinition GetChoice(int index) => _choices != null && index >= 0 && index < _choices.Length
            ? _choices[index] : null;

        public void Initiate()
        {
            if (_state.initiated || _state.installed || !isActiveAndEnabled)
                return;
            _state.initiated = true;
            StateChanged?.Invoke();
        }

        public void Select(int index)
        {
            PerkDefinition perk = GetChoice(index);
            if (!isActiveAndEnabled || !Initiated || Installed || SelectedPerk != null || perk == null)
                return;
            _state.perkId = perk.Id;
            StateChanged?.Invoke();
        }

        public bool TryInstall(AcquiredPlayerPerks perks)
        {
            if (!isActiveAndEnabled || Installed || SelectedPerk == null || perks == null ||
                !perks.TryAdd(SelectedPerk))
                return false;
            _state.installed = true;
            StateChanged?.Invoke();
            _onInstalled.Invoke();
            return true;
        }

        public string CapturePersistentState() => JsonUtility.ToJson(_state);

        public void RestorePersistentState(string serializedState, int stateVersion)
        {
            if (stateVersion != StateVersion || string.IsNullOrWhiteSpace(serializedState))
                throw new InvalidOperationException("Unsupported implant station save state.");
            State restored = JsonUtility.FromJson<State>(serializedState);
            if (restored == null || (restored.installed && string.IsNullOrEmpty(restored.perkId)) ||
                (!string.IsNullOrEmpty(restored.perkId) &&
                 (!restored.initiated || Array.Find(_choices ?? Array.Empty<PerkDefinition>(),
                     p => p != null && p.Id == restored.perkId) == null)))
                throw new InvalidOperationException("The saved implant choice is unavailable.");
            _state = restored;
            StateChanged?.Invoke();
        }

        [Serializable]
        private sealed class State
        {
            public bool initiated;
            public string perkId;
            public bool installed;
        }
    }
}
