using System;
using Failsafe.Scripts.World;
using Failsafe.UI.MainMenuNew;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Failsafe.UI.Terminal
{
    public sealed class DeactivationTerminalView : MonoBehaviour
    {
        [SerializeField] private ObjectDeactivator _deactivator;
        [SerializeField] private TMP_Text _status;
        [SerializeField] private TMP_Text _message;
        [SerializeField] private UnityEngine.UI.Image _statusIndicator;
        [SerializeField] private UnityEngine.UI.Button _actionButton;
        [SerializeField] private UnityEngine.UI.Button _closeButton;
        [SerializeField] private CanvasGroup _actionGroup;
        [Tooltip("Enable Escape and keyboard selection for the standalone screen-space window.")]
        [SerializeField] private bool _screenSpaceInput = true;

        [Header("Status text")]
        [SerializeField] private string _activeStatus = "Активна";
        [SerializeField] private string _inactiveStatus = "Отключена";
        [SerializeField] private string _activeMessage = "Отключение остановит все подключённые источники газа.";
        [SerializeField] private string _inactiveMessage = "Подача газа прекращена. Повторное отключение не требуется.";
        [SerializeField] private string _unavailableMessage = "Нет связи с системой.";
        [SerializeField] private string _failureMessage = "Команда не выполнена. Повторите попытку.";

        [Header("Menu style")]
        [SerializeField] private Color _accent = new Color32(221, 104, 21, 255);
        [SerializeField] private Color _ink = new Color32(13, 11, 9, 255);
        [SerializeField] private Color _inactiveColor = new Color32(188, 175, 158, 255);

        private GameObject _previousSelection;

        public bool IsOpen => gameObject.activeInHierarchy;
        public event Action Closed;

        private void Awake()
        {
            if (_status == null || _message == null || _statusIndicator == null ||
                _actionButton == null || _closeButton == null || _actionGroup == null)
            {
                Debug.LogError("Terminal UI references are incomplete.", this);
                enabled = false;
                return;
            }

            ConfigureButton(_actionButton);
            ConfigureButton(_closeButton);
            _actionButton.onClick.AddListener(Deactivate);
            _closeButton.onClick.AddListener(Close);
        }

        private void OnEnable()
        {
            if (_screenSpaceInput)
                _previousSelection = EventSystem.current?.currentSelectedGameObject;
            if (_deactivator != null)
                _deactivator.StateChanged += Refresh;

            Refresh();
        }

        private void OnDisable()
        {
            if (_deactivator != null)
                _deactivator.StateChanged -= Refresh;

            EventSystem events = EventSystem.current;
            if (_screenSpaceInput && events != null && events.currentSelectedGameObject != null &&
                events.currentSelectedGameObject.transform.IsChildOf(transform))
            {
                events.SetSelectedGameObject(
                    _previousSelection != null && _previousSelection.activeInHierarchy
                        ? _previousSelection
                        : null);
            }

            Closed?.Invoke();
        }

        private void Update()
        {
            if (_screenSpaceInput && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                Close();
        }

        public void Bind(ObjectDeactivator deactivator)
        {
            if (_deactivator != null)
                _deactivator.StateChanged -= Refresh;

            _deactivator = deactivator;
            if (isActiveAndEnabled)
            {
                if (_deactivator != null)
                    _deactivator.StateChanged += Refresh;
                Refresh();
            }
        }

        public void Open()
        {
            gameObject.SetActive(true);
            if (!enabled)
                return;

            Refresh();
            if (_screenSpaceInput)
                (_actionButton.interactable ? _actionButton : _closeButton).Select();
        }

        public void Close()
        {
            gameObject.SetActive(false);
        }

        private void Deactivate()
        {
            if (_deactivator == null)
                return;

            if (!_deactivator.TryDeactivate())
            {
                Refresh();
                if (!_deactivator.HasDeactivated)
                    _message.text = _failureMessage;
            }
        }

        private void Refresh()
        {
            bool connected = _deactivator != null;
            bool deactivated = connected && _deactivator.HasDeactivated;
            bool available = connected && !deactivated;

            _status.text = !connected ? "Недоступна" : deactivated ? _inactiveStatus : _activeStatus;
            _status.color = available ? _accent : _inactiveColor;
            _statusIndicator.color = _status.color;
            _message.text = !connected ? _unavailableMessage : deactivated ? _inactiveMessage : _activeMessage;
            _actionButton.interactable = available;
            _actionGroup.alpha = available ? 1f : 0.35f;

            if (_screenSpaceInput && !available &&
                EventSystem.current?.currentSelectedGameObject == _actionButton.gameObject)
                _closeButton.Select();
        }

        private void ConfigureButton(UnityEngine.UI.Button button)
        {
            if (button is MenuChoiceButton menuButton)
            {
                TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
                if (label == null || button.targetGraphic is not UnityEngine.UI.Image background)
                    return;

                menuButton.Configure(background,
                    label, _accent, _ink, highlightPointerSelection: false);
                menuButton.SetCaption(label.text);
            }
        }
    }
}
