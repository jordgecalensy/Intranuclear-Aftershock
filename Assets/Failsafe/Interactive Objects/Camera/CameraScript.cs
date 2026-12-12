using UnityEngine;

public class CameraScript : MonoBehaviour
{
    [SerializeField] private Camera _camera;
    [SerializeField] private Transform _cameraRotationPoint;
    [SerializeField] private float rotationSpeed = 10f;
    [SerializeField] private float verticalUpRotationLimit = 45f;
    [SerializeField] private float verticalDownRotationLimit = -45f;
    [SerializeField] private float horizontalLeftRotationLimit = 90f;
    [SerializeField] private float horizontalRightRotationLimit = -90f;
    [SerializeField] private int zoom = 50;
    private float defaultFOV;

    private void Start()
    {
        defaultFOV = _camera.fieldOfView;
    }

    public void SetCameraActive(RenderTexture renderTexture)
    {
        _camera.targetTexture = renderTexture;
        _camera.gameObject.SetActive(true);
    }

    public void SetCameraInactive()
    {
        if (_camera == null) return;

        _camera.gameObject.SetActive(false);
        _camera.targetTexture = null;
    }

    public void RotateCamera(float horizontalInput, float verticalInput)
    {
        if (!_camera.gameObject.activeInHierarchy || _cameraRotationPoint == null) return;

        float delta = rotationSpeed * Time.deltaTime;
        float horizontalDelta = horizontalInput * delta;
        float verticalDelta = verticalInput * delta;

        Vector3 euler = _cameraRotationPoint.eulerAngles;
        float vertical = NormalizeAngle(euler.x) - verticalDelta;
        float horizontal = NormalizeAngle(euler.y) + horizontalDelta;

        vertical = Mathf.Clamp(vertical, verticalDownRotationLimit, verticalUpRotationLimit);
        horizontal = Mathf.Clamp(horizontal, horizontalRightRotationLimit, horizontalLeftRotationLimit);

        _cameraRotationPoint.eulerAngles = new Vector3(vertical, horizontal, 0f);
    }

    private float NormalizeAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }

    public void zoomCamera(bool zoomIn)
    {
        if (!_camera.gameObject.activeInHierarchy) return;

        if (zoomIn)
        {
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, zoom, Time.deltaTime * 5f);
        }
        else
        {
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, defaultFOV, Time.deltaTime * 5f);
        }
    }
}
