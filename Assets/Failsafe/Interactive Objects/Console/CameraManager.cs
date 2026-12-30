using Failsafe.Player.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Управление камерами для консоли наблюдения. Позволяет переключаться между камерами, отображать их на экране и открывать их на весь экран.
/// </summary>
public class CameraManager : MonoBehaviour
{
    [SerializeField] private CameraScript[] cameraScript;
    [SerializeField] private TextMeshProUGUI cameraIndexText;
    [SerializeField] private RawImage cameraDisplay;
    [SerializeField] private int screenWidth = 378;
    [SerializeField] private int screenHeight = 320;
    [SerializeField] private Camera cameraConsole;
    [SerializeField, Min(0f)] private float previewDistance = 12f;
    public Camera CameraConsole => cameraConsole;
    private RenderTexture renderTexture;
    public RenderTexture RenderTexture => renderTexture;
    private int currentCameraIndex = 0;
    public int CurrentCameraIndex => currentCameraIndex;
    public CameraScript[] cameraScriptArray => cameraScript;
    private PlayerScreenScript _focusedPlayer;
    private Canvas _canvas;
    private Camera _previousEventCamera;
    internal CameraScript ActiveFeed => _activeFeed;
    private CameraScript _activeFeed;
    private Transform _viewer;
    private float _nextViewerLookup;

    private void Awake()
    {
        _canvas = GetComponentInParent<Canvas>(true);
        // Keep the authored pose and lens without rendering a second camera.
        if (cameraConsole != null)
        {
            cameraConsole.enabled = false;
            if (!transform.IsChildOf(cameraConsole.transform))
                cameraConsole.gameObject.SetActive(false);

            // An inactive camera would still raycast against its own screen.
            if (_canvas != null && _canvas.worldCamera == cameraConsole)
                _canvas.worldCamera = null;
        }

        UpdateCameraIndexText();
    }

    private void LateUpdate()
    {
        // The manager stays enabled while the minigame hides the monitor.
        if (!NeedsPreview())
        {
            StopFeed();
            return;
        }

        if (_activeFeed != null || cameraScript == null || cameraScript.Length == 0)
            return;

        CameraScript feed = cameraScript[currentCameraIndex];
        if (feed == null || cameraDisplay == null)
            return;

        if (renderTexture == null)
        {
            renderTexture = new RenderTexture(screenWidth, screenHeight, 16);
            cameraDisplay.texture = renderTexture;
        }

        feed.SetCameraActive(renderTexture);
        _activeFeed = feed;
    }

    private bool NeedsPreview()
    {
        if (cameraDisplay == null || !cameraDisplay.isActiveAndEnabled)
            return false;

        Canvas canvas = cameraDisplay.canvas;
        if (canvas == null || !canvas.isActiveAndEnabled)
            return false;

        if (_focusedPlayer != null || canvas.rootCanvas.renderMode != RenderMode.WorldSpace)
            return true;

        if (_viewer == null && Time.unscaledTime >= _nextViewerLookup)
        {
            _nextViewerLookup = Time.unscaledTime + 1f;
            PlayerView player = FindAnyObjectByType<PlayerView>();
            _viewer = player != null ? player.PlayerCamera : null;
        }

        if (_viewer == null)
            return true;

        Vector3 offset = cameraDisplay.transform.position - _viewer.position;
        return (previewDistance <= 0f || offset.sqrMagnitude <= previewDistance * previewDistance)
            && Vector3.Dot(_viewer.forward, offset) > -0.5f;
    }

    private void StopFeed()
    {
        if (_activeFeed != null)
            _activeFeed.SetCameraInactive();

        _activeFeed = null;
    }

    private void OnDisable()
    {
        StopFeed();
        ExitScreenCamera();
    }

    private void OnDestroy()
    {
        if (renderTexture == null)
            return;

        if (cameraDisplay != null && cameraDisplay.texture == renderTexture)
            cameraDisplay.texture = null;

        renderTexture.Release();
        Destroy(renderTexture);
    }

    internal void BeginFocus(PlayerScreenScript player, Camera playerCamera)
    {
        _focusedPlayer = player;
        if (_canvas == null)
            return;

        _previousEventCamera = _canvas.worldCamera;
        _canvas.worldCamera = playerCamera;
    }

    internal void EndFocus()
    {
        if (_canvas != null)
            _canvas.worldCamera = _previousEventCamera;

        _previousEventCamera = null;
        _focusedPlayer = null;
    }

    public void NextCamera() => SwitchCamera(1);
    public void PreviousCamera() => SwitchCamera(-1);

    private void SwitchCamera(int direction)
    {
        if (cameraScript == null || cameraScript.Length == 0)
            return;

        StopFeed();
        currentCameraIndex = (currentCameraIndex + direction + cameraScript.Length) % cameraScript.Length;
        UpdateCameraIndexText();
    }

    public void ToggleScreenCamera()
    {
        if (_focusedPlayer != null)
            ExitScreenCamera();
        else
            EnterScreenCamera();
    }

    public void ExitScreenCamera()
    {
        if (_focusedPlayer != null)
            _focusedPlayer.ExitFullScreen();
    }

    public void EnterScreenCamera()
    {
        if (!isActiveAndEnabled || PlayerScreenScript.IsCameraFullScreen)
            return;

        // The player can spawn or respawn after this terminal.
        var player = FindAnyObjectByType<PlayerScreenScript>();
        if (player != null)
            player.InFullScreen(this);
        else
            Debug.LogWarning("Cannot focus terminal. No active player screen controller found.", this);
    }

    private void UpdateCameraIndexText()
    {
        if (cameraIndexText != null)
            cameraIndexText.text = $"CAM{currentCameraIndex + 1}";
    }
}
