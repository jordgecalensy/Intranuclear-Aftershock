using System.Collections;
using Failsafe.Player;
using Failsafe.PlayerMovements;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.Terminal;
using UnityEngine;
using UnityEngine.Events;
using VContainer;

namespace Failsafe.LevelEnd
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class LevelEndTrigger : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float _fadeSeconds = 1f;
        [SerializeField] private RectTransform _creditsPrefab;
        [SerializeField, Min(0f)] private float _creditsSeconds = 3f;
        [SerializeField] private UnityEvent _onCreditsStarted = new();
        [SerializeField] private UnityEvent _onCreditsFinished = new();

        private bool _triggered;
        private PlayerControlBlocker _controls;
        private IHealth _health;
        private ScreenFadeView _fade;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other) => TryStart(other);
        private void OnTriggerStay(Collider other) => TryStart(other);

        private void TryStart(Collider other)
        {
            if (_triggered || !isActiveAndEnabled || Time.timeScale <= 0f ||
                other is not CharacterController controller || !controller.enabled)
                return;

            var player = controller.GetComponentInParent<PlayerLifetimeScope>();
            if (player == null || player.Container == null)
                return;

            var controls = player.Container.Resolve<PlayerControlBlocker>();
            var health = player.Container.Resolve<IHealth>();
            if (controls.HasAnyLock || health.IsDead ||
                player.Container.Resolve<IRunSessionCoordinator>().IsBusy ||
                !player.Container.Resolve<InputHandler>().IsGameplayInputEnabled)
                return;

            _triggered = true;
            _controls = controls;
            _health = health;
            _health.OnDeath += Cancel;
            _controls.AddLock(PlayerControlLockIds.Cutscene, PlayerControlBlock.All);
            StartCoroutine(PlayEnding());
        }

        private IEnumerator PlayEnding()
        {
            try
            {
                _fade = ScreenFadeView.Create();
                yield return _fade.FadeTo(1f, _fadeSeconds);

                // The fade canvas is above the HUD. Mount the credits above its black image.
                if (_creditsPrefab != null)
                    Instantiate(_creditsPrefab, _fade.transform, false);

                _onCreditsStarted.Invoke();
                yield return new WaitForSecondsRealtime(_creditsSeconds);
                _onCreditsFinished.Invoke();

                if (_fade != null)
                    yield return _fade.FadeTo(0f, _fadeSeconds);
            }
            finally
            {
                Release();
            }
        }

        private void OnDisable() => Cancel();

        private void Cancel()
        {
            StopAllCoroutines();
            Release();
        }

        private void Release()
        {
            if (_health != null)
                _health.OnDeath -= Cancel;
            _health = null;
            if (_controls != null)
                _controls.RemoveLock(PlayerControlLockIds.Cutscene);
            _controls = null;
            if (_fade != null)
                Destroy(_fade.gameObject);
            _fade = null;
        }
    }
}
