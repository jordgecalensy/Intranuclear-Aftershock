using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using Failsafe.Player;
using Failsafe.PlayerMovements;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.Terminal;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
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
        [SerializeField, Min(0f)] private float _creditsFadeSeconds = 0.35f;
        [SerializeField, Min(0f)] private float _afterAllCheckedDelay = 0.45f;
        [SerializeField] private bool _returnToMainMenu = true;
        [SerializeField] private UnityEvent _onCreditsStarted = new();
        [SerializeField] private UnityEvent _onCreditsFinished = new();

        private bool _triggered;
        private PlayerControlBlocker _controls;
        private IHealth _health;
        private InputHandler _input;
        private global::CursorLock _cursor;
        private IRunSessionCoordinator _runs;
        private ScreenFadeView _fade;
        private GameObject _ownedEventSystem;
        private float _previousTimeScale = 1f;
        private bool _timeScaleFrozen;
        private bool _previousInputEnabled;
        private bool _inputDisabled;
        private bool _previousCursorLock;
        private bool _cursorUnlocked;
        private bool _returningToMainMenu;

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
            var runs = player.Container.Resolve<IRunSessionCoordinator>();
            var input = player.Container.Resolve<InputHandler>();
            if (controls.HasAnyLock || health.IsDead || runs.IsBusy || !input.IsGameplayInputEnabled)
                return;

            player.Container.TryResolve(out global::CursorLock cursor);

            _triggered = true;
            _controls = controls;
            _health = health;
            _runs = runs;
            _input = input;
            _cursor = cursor;
            _health.OnDeath += Cancel;
            _controls.AddLock(PlayerControlLockIds.Cutscene, PlayerControlBlock.All);
            _previousInputEnabled = _input.IsGameplayInputEnabled;
            _input.SetGameplayInputEnabled(false);
            _inputDisabled = true;
            StartCoroutine(PlayEnding());
        }

        private IEnumerator PlayEnding()
        {
            bool keepFadeUntilSceneUnloads = false;
            try
            {
                _fade = ScreenFadeView.Create();
                yield return _fade.FadeTo(1f, _fadeSeconds);

                // Freeze world simulation once the screen is black so hazards cannot
                // interrupt the player while confirming the credits document.
                if (_health != null)
                    _health.OnDeath -= Cancel;
                _previousTimeScale = Time.timeScale;
                _timeScaleFrozen = true;
                Time.timeScale = 0f;

                CreditsScreenView interactiveCredits = null;
                if (_creditsPrefab != null)
                {
                    PrepareFadeCanvasForCredits(_fade);
                    RectTransform instance = Instantiate(_creditsPrefab, _fade.transform, false);
                    interactiveCredits = instance.GetComponentInChildren<CreditsScreenView>(true);
                }

                _onCreditsStarted.Invoke();

                if (interactiveCredits != null)
                {
                    EnsureEventSystem();
                    UnlockCursor();

                    interactiveCredits.ResetProgress();
                    interactiveCredits.SetInteractable(false);
                    interactiveCredits.CanvasGroup.alpha = 0f;
                    yield return interactiveCredits.FadeTo(1f, _creditsFadeSeconds);
                    interactiveCredits.SetInteractable(true);

                    yield return new WaitUntil(() => interactiveCredits == null || interactiveCredits.IsCompleted);

                    if (interactiveCredits != null)
                    {
                        if (_afterAllCheckedDelay > 0f)
                            yield return new WaitForSecondsRealtime(_afterAllCheckedDelay);

                        yield return interactiveCredits.FadeTo(0f, _creditsFadeSeconds);
                    }

                    _onCreditsFinished.Invoke();

                    if (_returnToMainMenu && _runs != null)
                    {
                        _returningToMainMenu = true;
                        global::MainMenu.SkipTitleOnReturn();

                        RunSaveOperationResult result = RunSaveOperationResult.Failure("Main menu load did not complete.");
                        bool loadFinished = false;
                        ReturnToMainMenuAsync(r =>
                        {
                            result = r;
                            loadFinished = true;
                        }).Forget();

                        yield return new WaitUntil(() => loadFinished);

                        if (result.Succeeded)
                        {
                            RestoreTimeScale();
                            keepFadeUntilSceneUnloads = true;
                            yield break;
                        }

                        _returningToMainMenu = false;
                        RunSaveLog.Error(
                            RunSaveLog.Menu,
                            $"{nameof(LevelEndTrigger)} failed to return to the main menu: {result.Error}",
                            this);

                        if (_fade != null)
                            yield return _fade.FadeTo(0f, _fadeSeconds);
                    }
                    else if (_fade != null)
                    {
                        yield return _fade.FadeTo(0f, _fadeSeconds);
                    }
                }
                else
                {
                    yield return new WaitForSecondsRealtime(_creditsSeconds);
                    _onCreditsFinished.Invoke();

                    if (_fade != null)
                        yield return _fade.FadeTo(0f, _fadeSeconds);
                }
            }
            finally
            {
                Release(keepFadeCanvas: keepFadeUntilSceneUnloads);
            }
        }

        private async UniTaskVoid ReturnToMainMenuAsync(Action<RunSaveOperationResult> onCompleted)
        {
            try
            {
                RunSaveOperationResult result = await _runs.ReturnToMainMenuAsync();
                onCompleted?.Invoke(result);
            }
            catch (Exception exception)
            {
                onCompleted?.Invoke(RunSaveOperationResult.Failure(exception.Message));
            }
        }

        public static void PrepareFadeCanvasForCredits(ScreenFadeView fade)
        {
            if (fade == null)
                return;

            GameObject root = fade.gameObject;
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0)
                root.layer = uiLayer;

            if (!root.TryGetComponent(out UnityEngine.UI.CanvasScaler scaler))
                scaler = root.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (!root.TryGetComponent(out UnityEngine.UI.GraphicRaycaster _))
                root.AddComponent<UnityEngine.UI.GraphicRaycaster>();

            if (root.TryGetComponent(out CanvasGroup group))
            {
                group.interactable = true;
                group.blocksRaycasts = true;
            }
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null)
                return;

            _ownedEventSystem = new GameObject("Credits Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            SceneManager.MoveGameObjectToScene(_ownedEventSystem, gameObject.scene);
        }

        private void UnlockCursor()
        {
            if (_cursor != null)
            {
                _previousCursorLock = _cursor.IsCursorLocked;
                _cursor.SetCursorLocked(false);
            }
            else
            {
                _previousCursorLock = Cursor.lockState == CursorLockMode.Locked;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            _cursorUnlocked = true;
        }

        private void RestoreTimeScale()
        {
            if (!_timeScaleFrozen)
                return;

            Time.timeScale = _previousTimeScale;
            _timeScaleFrozen = false;
        }

        private void OnDisable() => Cancel();

        private void Cancel()
        {
            StopAllCoroutines();
            Release(keepFadeCanvas: false);
        }

        private void Release(bool keepFadeCanvas)
        {
            RestoreTimeScale();

            bool restoreGameplayState = !_returningToMainMenu && (_health == null || !_health.IsDead);

            if (_health != null)
                _health.OnDeath -= Cancel;
            _health = null;

            if (_ownedEventSystem != null)
                Destroy(_ownedEventSystem);
            _ownedEventSystem = null;

            if (!keepFadeCanvas)
            {
                if (_cursorUnlocked && restoreGameplayState)
                {
                    if (_cursor != null)
                    {
                        _cursor.SetCursorLocked(_previousCursorLock);
                    }
                    else
                    {
                        Cursor.lockState = _previousCursorLock ? CursorLockMode.Locked : CursorLockMode.None;
                        Cursor.visible = !_previousCursorLock;
                    }
                }
                _cursorUnlocked = false;
                _cursor = null;

                if (_inputDisabled && restoreGameplayState && _input != null)
                    _input.SetGameplayInputEnabled(_previousInputEnabled);
                _inputDisabled = false;
                _input = null;

                if (_controls != null)
                    _controls.RemoveLock(PlayerControlLockIds.Cutscene);
                _controls = null;

                if (_fade != null)
                    Destroy(_fade.gameObject);
                _fade = null;
            }

            _runs = null;
        }
    }
}
