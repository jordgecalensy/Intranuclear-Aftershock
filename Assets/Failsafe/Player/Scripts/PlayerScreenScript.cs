using Failsafe.Player.View;
using Failsafe.PlayerMovements;
using Failsafe.Scripts.Health;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer;

public class PlayerScreenScript : MonoBehaviour
{
    private static PlayerScreenScript _active;
    public static bool IsCameraFullScreen => _active != null;

    [SerializeField] private Camera PlayerCamera;
    private CameraManager _cameraManager;
    private PlayerFocusSession _focus;
    private InputHandler _inputHandler;
    private IHealth _health;
    private float _savedFieldOfView;

    [Inject]
    private void Construct(Camera camera, InputHandler input, IHealth health,
        PlayerControlBlocker controls, PlayerCameraPoseOverride pose, CursorLock cursor)
    {
        PlayerCamera = camera;
        _inputHandler = input;
        _health = health;
        _focus ??= new PlayerFocusSession(controls, pose, cursor, PlayerControlLockIds.TerminalOpened);
    }

    public void InFullScreen(CameraManager cameraManager)
    {
        if (IsCameraFullScreen || !isActiveAndEnabled || cameraManager == null ||
            !cameraManager.isActiveAndEnabled)
            return;

        Camera anchor = cameraManager.CameraConsole;
        if (_focus == null || PlayerCamera == null || anchor == null)
        {
            Debug.LogWarning("Cannot focus terminal. Check the player scope and console camera.", cameraManager);
            return;
        }

        if (_health.IsDead)
            return;

        if (!_focus.TryOpen(cameraManager, anchor.transform, out string error))
        {
            Debug.LogWarning(error, cameraManager);
            return;
        }

        _active = this;
        _cameraManager = cameraManager;
        _savedFieldOfView = PlayerCamera.fieldOfView;
        PlayerCamera.fieldOfView = anchor.fieldOfView;
        cameraManager.BeginFocus(this, PlayerCamera);
    }

    private void Update()
    {
        if (_active != this)
            return;

        if (_cameraManager == null || _cameraManager.CameraConsole == null ||
            PlayerCamera == null || _health.IsDead || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            ExitFullScreen();
            return;
        }

        CameraScript feed = _cameraManager.ActiveFeed;
        if (feed == null)
            return;

        feed.zoomCamera(_inputHandler.ZoomTriggered);
        Vector2 movement = _inputHandler.MovementInput;
        if (movement != Vector2.zero)
            feed.RotateCamera(movement.x, movement.y);
    }

    private void OnDisable() => ExitFullScreen();

    public void ExitFullScreen()
    {
        if (!ReferenceEquals(_active, this))
            return;

        _active = null;
        if (_cameraManager != null)
            _cameraManager.EndFocus();

        if (PlayerCamera != null)
            PlayerCamera.fieldOfView = _savedFieldOfView;

        _focus.TryClose(_cameraManager, out _);
        _cameraManager = null;
    }

    // Existing console UnityEvents use these methods.
    public void RotateCameraHorizontal(float horizontalInput)
    {
        if (_cameraManager != null && _cameraManager.ActiveFeed != null)
            _cameraManager.ActiveFeed.RotateCamera(horizontalInput, 0f);
    }

    public void RotateCameraVertical(float verticalInput)
    {
        if (_cameraManager != null && _cameraManager.ActiveFeed != null)
            _cameraManager.ActiveFeed.RotateCamera(0f, verticalInput);
    }

    public void NextCamera()
    {
        if (_cameraManager != null)
            _cameraManager.NextCamera();
    }

    public void PreviousCamera()
    {
        if (_cameraManager != null)
            _cameraManager.PreviousCamera();
    }

    public void ZoomCamera(bool zoomIn)
    {
        if (_cameraManager != null && _cameraManager.ActiveFeed != null)
            _cameraManager.ActiveFeed.zoomCamera(zoomIn);
    }
}
