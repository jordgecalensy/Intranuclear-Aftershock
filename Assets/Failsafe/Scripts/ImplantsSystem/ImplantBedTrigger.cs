using System.Collections;
using Failsafe.Player;
using Failsafe.PlayerMovements;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.Terminal;
using UnityEngine;
using VContainer;

namespace Failsafe.Implants
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ImplantBedTrigger : MonoBehaviour
    {
        [SerializeField] private ImplantStation _station;
        [SerializeField, Min(0.01f)] private float _fadeSeconds = 0.6f;
        [SerializeField, Min(0f)] private float _procedureSeconds = 1.5f;

        private Coroutine _procedure;
        private PlayerControlBlocker _controls;
        private IHealth _health;
        private ScreenFadeView _fade;
        private bool _failed;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerStay(Collider other)
        {
            if (_failed || _procedure != null || _station == null || _station.Installed ||
                _station.SelectedPerk == null || Time.timeScale <= 0f)
                return;
            PlayerLifetimeScope player = other.GetComponentInParent<PlayerLifetimeScope>();
            if (player == null || player.Container == null)
                return;
            if (player.Container.Resolve<IRunSessionCoordinator>().IsBusy ||
                !player.Container.Resolve<InputHandler>().IsGameplayInputEnabled)
                return;
            _health = player.Container.Resolve<IHealth>();
            _controls = player.Container.Resolve<PlayerControlBlocker>();
            if (_health.IsDead || _controls.HasAnyLock)
            {
                _health = null;
                _controls = null;
                return;
            }
            _controls.AddLock(PlayerControlLockIds.Implantation, PlayerControlBlock.All);
            _health.OnDeath += Cancel;
            _procedure = StartCoroutine(Install(player.Container.Resolve<AcquiredPlayerPerks>()));
        }

        private IEnumerator Install(AcquiredPlayerPerks perks)
        {
            _fade = ScreenFadeView.Create();
            try
            {
                yield return _fade.FadeTo(1f, _fadeSeconds);
                if (_health != null && !_health.IsDead && !_station.TryInstall(perks))
                {
                    _failed = true;
                    Debug.LogError("The selected implant could not be applied. Check the perk catalog and effects.", this);
                }
                yield return new WaitForSecondsRealtime(_procedureSeconds);
                yield return _fade.FadeTo(0f, _fadeSeconds);
            }
            finally
            {
                Release();
                _procedure = null;
            }
        }

        private void OnDisable() => Cancel();

        private void OnTriggerExit(Collider other)
        {
            if (other.GetComponentInParent<PlayerLifetimeScope>() != null)
                _failed = false;
        }

        private void Cancel()
        {
            if (_procedure != null)
                StopCoroutine(_procedure);
            _procedure = null;
            Release();
        }

        private void Release()
        {
            if (_health != null)
                _health.OnDeath -= Cancel;
            _health = null;
            if (_controls != null)
                _controls.RemoveLock(PlayerControlLockIds.Implantation);
            _controls = null;
            if (_fade != null)
                Destroy(_fade.gameObject);
            _fade = null;
        }
    }
}
