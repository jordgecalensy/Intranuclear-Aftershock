using Failsafe.Scripts.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Failsafe.UI.Terminal
{
    // Standalone UI demonstration; gameplay input is owned by the player integration.
    public sealed class TerminalUIDemo : MonoBehaviour
    {
        [SerializeField] private DeactivationTerminalView _viewPrefab;
        [SerializeField] private ObjectDeactivator _deactivator;

        private DeactivationTerminalView _view;
        private CursorLockMode _previousCursorMode;
        private bool _previousCursorVisible;

        private void Start()
        {
            _previousCursorMode = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _view = Instantiate(_viewPrefab);
            _view.Bind(_deactivator);
            _view.Open();
        }

        private void Update()
        {
            if (_view != null && !_view.IsOpen && Keyboard.current?.spaceKey.wasPressedThisFrame == true)
                _view.Open();
        }

        private void OnDestroy()
        {
            if (_view != null)
                Destroy(_view.gameObject);

            Cursor.lockState = _previousCursorMode;
            Cursor.visible = _previousCursorVisible;
        }
    }
}
