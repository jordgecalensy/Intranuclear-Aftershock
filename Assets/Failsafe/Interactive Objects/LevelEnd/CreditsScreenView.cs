using System;
using System.Collections;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Failsafe.LevelEnd
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class CreditsScreenView : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.RawImage _documentImage;
        [SerializeField] private UnityEngine.UI.AspectRatioFitter _documentAspectFitter;
        [SerializeField] private CreditsCheckbox[] _checkboxes = Array.Empty<CreditsCheckbox>();

        [Header("Audio (Optional)")]
        [SerializeField] private EventReference _checkboxCheckedSound;
        [SerializeField] private EventReference _checkboxUncheckedSound;
        [SerializeField] private EventReference _allCheckedSound;

        [Header("Events")]
        [SerializeField] private UnityEvent _onAllChecked = new();

        private CanvasGroup _canvasGroup;
        private bool _interactable = true;
        private bool _subscribed;

        public CanvasGroup CanvasGroup => _canvasGroup != null ? _canvasGroup : (_canvasGroup = GetComponent<CanvasGroup>());
        public IReadOnlyList<CreditsCheckbox> Checkboxes => _checkboxes;
        public int TotalCount => _checkboxes != null ? _checkboxes.Length : 0;
        public bool IsCompleted { get; private set; }
        public bool IsInteractable => _interactable;

        public int CheckedCount
        {
            get
            {
                if (_checkboxes == null)
                    return 0;

                int count = 0;
                for (int i = 0; i < _checkboxes.Length; i++)
                {
                    if (_checkboxes[i] != null && _checkboxes[i].IsChecked)
                        count++;
                }

                return count;
            }
        }

        public bool AreAllChecked => TotalCount > 0 && CheckedCount == TotalCount;

        public event Action<int, bool> CheckboxChanged;
        public event Action AllCheckedCompleted;

        private void Awake()
        {
            EnsureInitialized();
            ResetProgress();
        }

        private void OnEnable()
        {
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            UnbindCheckboxes();
        }

        private void EnsureInitialized()
        {
            if (_canvasGroup == null)
                _canvasGroup = GetComponent<CanvasGroup>();

            SyncDocumentAspectRatio();
            BindCheckboxes();
        }

        private void Update()
        {
            if (!_interactable || IsCompleted || _checkboxes == null || _checkboxes.Length == 0)
                return;

            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null || eventSystem.currentSelectedGameObject != null)
                return;

            if (WasNavigationPressed())
                SelectFirstUnchecked();
        }

        public void Configure(
            UnityEngine.UI.RawImage documentImage,
            UnityEngine.UI.AspectRatioFitter aspectFitter,
            CreditsCheckbox[] checkboxes)
        {
            UnbindCheckboxes();
            _documentImage = documentImage;
            _documentAspectFitter = aspectFitter;
            _checkboxes = checkboxes ?? Array.Empty<CreditsCheckbox>();
            SyncDocumentAspectRatio();
            BindCheckboxes();
            ResetProgress();
        }

        public void ResetProgress()
        {
            EnsureInitialized();
            IsCompleted = false;
            if (_checkboxes != null)
            {
                for (int i = 0; i < _checkboxes.Length; i++)
                    _checkboxes[i]?.ResetState();
            }

            SetInteractable(true);
        }

        public void SetInteractable(bool interactable)
        {
            EnsureInitialized();
            _interactable = interactable;
            CanvasGroup group = CanvasGroup;
            if (group != null)
            {
                group.interactable = interactable;
                group.blocksRaycasts = true;
            }

            if (_checkboxes == null)
                return;

            for (int i = 0; i < _checkboxes.Length; i++)
                _checkboxes[i]?.SetInteractable(interactable);
        }

        public void SetCheckboxChecked(int index, bool value)
        {
            if (IsCompleted || _checkboxes == null || index < 0 || index >= _checkboxes.Length)
                return;

            _checkboxes[index]?.SetChecked(value, notify: true);
        }

        public void SelectFirstUnchecked()
        {
            if (_checkboxes == null || EventSystem.current == null)
                return;

            for (int i = 0; i < _checkboxes.Length; i++)
            {
                CreditsCheckbox box = _checkboxes[i];
                if (box != null && !box.IsChecked && box.Button != null && box.Button.interactable)
                {
                    EventSystem.current.SetSelectedGameObject(box.Button.gameObject);
                    return;
                }
            }
        }

        public IEnumerator FadeTo(float targetAlpha, float seconds)
        {
            CanvasGroup group = CanvasGroup;
            if (group == null)
                yield break;

            if (seconds <= 0f)
            {
                group.alpha = targetAlpha;
                yield break;
            }

            float start = group.alpha;
            for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(start, targetAlpha, elapsed / seconds);
                yield return null;
            }

            group.alpha = targetAlpha;
        }

        private void SyncDocumentAspectRatio()
        {
            if (_documentImage == null || _documentAspectFitter == null || _documentImage.texture == null)
                return;

            Texture texture = _documentImage.texture;
            if (texture.height > 0)
                _documentAspectFitter.aspectRatio = (float)texture.width / texture.height;
        }

        private void BindCheckboxes()
        {
            if (_subscribed || _checkboxes == null)
                return;

            for (int i = 0; i < _checkboxes.Length; i++)
            {
                CreditsCheckbox checkbox = _checkboxes[i];
                if (checkbox == null)
                    continue;

                checkbox.StateChanged += HandleCheckboxStateChanged;
            }

            ConfigureKeyboardNavigation();
            _subscribed = true;
        }

        private void UnbindCheckboxes()
        {
            if (!_subscribed || _checkboxes == null)
                return;

            for (int i = 0; i < _checkboxes.Length; i++)
            {
                CreditsCheckbox checkbox = _checkboxes[i];
                if (checkbox != null)
                    checkbox.StateChanged -= HandleCheckboxStateChanged;
            }

            _subscribed = false;
        }

        private void ConfigureKeyboardNavigation()
        {
            if (_checkboxes == null || _checkboxes.Length == 0)
                return;

            for (int i = 0; i < _checkboxes.Length; i++)
            {
                CreditsCheckbox current = _checkboxes[i];
                if (current == null || current.Button == null)
                    continue;

                CreditsCheckbox previous = _checkboxes[(i - 1 + _checkboxes.Length) % _checkboxes.Length];
                CreditsCheckbox next = _checkboxes[(i + 1) % _checkboxes.Length];

                current.Button.navigation = new UnityEngine.UI.Navigation
                {
                    mode = UnityEngine.UI.Navigation.Mode.Explicit,
                    selectOnUp = previous != null ? previous.Button : null,
                    selectOnDown = next != null ? next.Button : null
                };
            }
        }

        private void HandleCheckboxStateChanged(CreditsCheckbox checkbox, bool isChecked)
        {
            if (IsCompleted)
                return;

            int index = Array.IndexOf(_checkboxes, checkbox);
            PlayOneShotSafe(isChecked ? _checkboxCheckedSound : _checkboxUncheckedSound);
            CheckboxChanged?.Invoke(index, isChecked);

            if (!AreAllChecked)
                return;

            IsCompleted = true;
            SetInteractable(false);
            PlayOneShotSafe(_allCheckedSound);
            _onAllChecked.Invoke();
            AllCheckedCompleted?.Invoke();
        }

        private static void PlayOneShotSafe(EventReference sound)
        {
            if (sound.IsNull || !RuntimeManager.IsInitialized)
                return;

            try
            {
                RuntimeManager.PlayOneShot(sound);
            }
            catch (EventNotFoundException)
            {
                // Ignore unconfigured optional FMOD events.
            }
        }

        private static bool WasNavigationPressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null &&
                (keyboard.downArrowKey.wasPressedThisFrame ||
                 keyboard.upArrowKey.wasPressedThisFrame ||
                 keyboard.wKey.wasPressedThisFrame ||
                 keyboard.sKey.wasPressedThisFrame ||
                 keyboard.tabKey.wasPressedThisFrame))
            {
                return true;
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null &&
                (gamepad.dpad.down.wasPressedThisFrame ||
                 gamepad.dpad.up.wasPressedThisFrame))
            {
                return true;
            }

            return false;
        }
    }
}
