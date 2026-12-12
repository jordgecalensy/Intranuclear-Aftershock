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
    private PlayerScreenScript playerScreenModalScript;
    private CameraScript _activeFeed;
    private Transform _viewer;
    private bool _fullScreen;
    private float _nextViewerLookup;

    private void Start()
    {
        playerScreenModalScript = FindAnyObjectByType<PlayerScreenScript>();
        SetFullScreenCamera(false);
        UpdateCameraIndexText();
    }

    private void LateUpdate()
    {
        // The manager stays enabled while the minigame hides the monitor.
        if (!_fullScreen && !NeedsPreview())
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

        if (canvas.rootCanvas.renderMode != RenderMode.WorldSpace)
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
        if (_fullScreen)
            SetFullScreenCamera(false);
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

    public void SetFullScreenCamera(bool on)
    {
        _fullScreen = on;
        if (cameraConsole == null)
            return;

        cameraConsole.enabled = on;
        cameraConsole.gameObject.SetActive(on);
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
        if (playerScreenModalScript != null)
        {
            if (PlayerScreenScript.IsCameraFullScreen)
            {
                playerScreenModalScript.ExitFullScreen();
            }
            else
            {
                playerScreenModalScript.InFullScreen(this);
            }
        }
    }

    public void ExitScreenCamera()
    {
        if (playerScreenModalScript != null && PlayerScreenScript.IsCameraFullScreen)
        {
            playerScreenModalScript.ExitFullScreen();
        }
    }

    public void EnterScreenCamera()
    {
        if (playerScreenModalScript != null && !PlayerScreenScript.IsCameraFullScreen)
        {
            playerScreenModalScript.InFullScreen(this);
        }
    }

    private void UpdateCameraIndexText()
    {
        if (cameraIndexText != null)
            cameraIndexText.text = $"CAM{currentCameraIndex + 1}";
    }
}
