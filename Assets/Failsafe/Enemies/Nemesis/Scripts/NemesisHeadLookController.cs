using UnityEngine;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Drives Nemesis's camera-head tracking (Neck + Head) toward the player's eyes and adds
    /// subtle upper-torso cover-peek leaning (Spine/Thorax) in LateUpdate on top of Animator clips,
    /// using axis-agnostic rest-pose calibration so it works identically regardless of FBX bone roll.
    /// </summary>
    public sealed class NemesisHeadLookController : MonoBehaviour
    {
        [SerializeField] private Transform _spineBone;
        [SerializeField] private Transform _thoraxBone;
        [SerializeField] private Transform _neckBone;
        [SerializeField] private Transform _headBone;
        [SerializeField] private float _maxYawDegrees = 68f;
        [SerializeField] private float _maxPitchDegrees = 52f;
        [SerializeField] private float _peekLeanDegrees = 22f;
        [SerializeField] private float _smoothSpeed = 8f;

        private Transform _lookTarget;
        private float _targetWeight;
        private float _currentWeight;
        private float _targetLeanSide;
        private float _currentLeanSide;

        private bool _calibrated;
        private Vector3 _headLocalForward = Vector3.forward;
        private Vector3 _neckLocalForward = Vector3.forward;
        private Vector3 _spineLocalForward = Vector3.forward;

        public Vector3 HeadWorldPosition => _headBone != null
            ? _headBone.position
            : transform.position + Vector3.up * 2.02f;

        public float CurrentLeanSide => _currentLeanSide;

        private void Awake()
        {
            ResolveBonesIfMissing();
            CalibrateLocalAxes();
        }

        public void SetLookTarget(Transform target, float weight = 1f)
        {
            _lookTarget = target;
            _targetWeight = Mathf.Clamp01(weight);
        }

        public void SetPeekLean(float leanSide)
        {
            _targetLeanSide = Mathf.Clamp(leanSide, -1f, 1f);
        }

        public void ClearLookAndLean()
        {
            _targetWeight = 0f;
            _targetLeanSide = 0f;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            _currentWeight = Mathf.MoveTowards(_currentWeight, _targetWeight, _smoothSpeed * dt);
            _currentLeanSide = Mathf.MoveTowards(_currentLeanSide, _targetLeanSide, _smoothSpeed * 0.75f * dt);

            if (_currentWeight <= 0.001f && Mathf.Abs(_currentLeanSide) <= 0.001f)
                return;

            ResolveBonesIfMissing();
            if (!_calibrated)
                CalibrateLocalAxes();

            // 1. Subtle lateral torso lean when peeking around a cover corner (-1 = lean left, +1 = lean right)
            if (Mathf.Abs(_currentLeanSide) > 0.01f)
            {
                float totalRoll = -_currentLeanSide * _peekLeanDegrees; // roll around character forward leans top toward +right / -left
                Vector3 rollAxisWorld = transform.forward;

                if (_spineBone != null)
                    _spineBone.rotation = Quaternion.AngleAxis(totalRoll * 0.45f, rollAxisWorld) * _spineBone.rotation;
                if (_thoraxBone != null)
                    _thoraxBone.rotation = Quaternion.AngleAxis(totalRoll * 0.55f, rollAxisWorld) * _thoraxBone.rotation;
            }

            // 2. Camera-head aim directly at player's eyes so the camera lens tracks the player around corners
            if (_currentWeight > 0.01f && _lookTarget != null && _headBone != null)
            {
                Vector3 toTarget = _lookTarget.position - _headBone.position;
                if (toTarget.sqrMagnitude < 0.01f)
                    return;

                Vector3 desiredDir = ClampLookDirection(toTarget.normalized);

                if (_neckBone != null)
                    ApplyBoneAim(_neckBone, _neckLocalForward, desiredDir, _currentWeight * 0.35f);

                ApplyBoneAim(_headBone, _headLocalForward, desiredDir, _currentWeight * 0.85f);
            }
        }

        private Vector3 ClampLookDirection(Vector3 worldDir)
        {
            Vector3 localDir = transform.InverseTransformDirection(worldDir);
            float yaw = Mathf.Atan2(localDir.x, Mathf.Max(0.001f, localDir.z)) * Mathf.Rad2Deg;
            float horiz = Mathf.Sqrt(localDir.x * localDir.x + localDir.z * localDir.z);
            float pitch = Mathf.Atan2(localDir.y, Mathf.Max(0.001f, horiz)) * Mathf.Rad2Deg;

            yaw = Mathf.Clamp(yaw, -_maxYawDegrees, _maxYawDegrees);
            pitch = Mathf.Clamp(pitch, -_maxPitchDegrees, _maxPitchDegrees);

            Quaternion clampedLocal = Quaternion.Euler(-pitch, yaw, 0f);
            return transform.TransformDirection(clampedLocal * Vector3.forward).normalized;
        }

        private static void ApplyBoneAim(Transform bone, Vector3 boneLocalForward, Vector3 desiredWorldDir, float weight)
        {
            Vector3 currentForward = (bone.rotation * boneLocalForward).normalized;
            Quaternion delta = Quaternion.FromToRotation(currentForward, desiredWorldDir);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(weight)) * bone.rotation;
        }

        private void ResolveBonesIfMissing()
        {
            if (_headBone != null && _neckBone != null && _spineBone != null)
                return;

            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (_spineBone == null && t.name == "Spine") _spineBone = t;
                else if (_thoraxBone == null && t.name == "Thorax") _thoraxBone = t;
                else if (_neckBone == null && t.name == "Neck") _neckBone = t;
                else if (_headBone == null && t.name == "Head") _headBone = t;
            }
        }

        private void CalibrateLocalAxes()
        {
            if (_headBone != null)
                _headLocalForward = (Quaternion.Inverse(_headBone.rotation) * transform.forward).normalized;
            if (_neckBone != null)
                _neckLocalForward = (Quaternion.Inverse(_neckBone.rotation) * transform.forward).normalized;
            if (_spineBone != null)
                _spineLocalForward = (Quaternion.Inverse(_spineBone.rotation) * transform.forward).normalized;

            _calibrated = _headBone != null;
        }
    }
}
