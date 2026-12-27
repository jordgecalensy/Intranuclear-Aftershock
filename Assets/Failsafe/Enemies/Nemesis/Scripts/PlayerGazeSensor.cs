using Failsafe.Player.View;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Inverted perception sensor: determines whether the PLAYER is looking at Nemesis
    /// (camera cone + unobstructed line-of-sight) and accumulates sustained gaze duration
    /// with smooth decay so quick camera jitters cannot trivially cheese the 4s flash rule.
    /// </summary>
    public sealed class PlayerGazeSensor : MonoBehaviour
    {
        private const float BodyAngularRadiusMeters = 0.42f;
        private const float CloseProximityMaxVerticalDelta = 2.4f;

        [SerializeField] private Transform[] _visibilitySamplePoints;

        private PlayerView _playerView;
        private Camera _playerCamera;
        private float _nextResolveAt;

        public bool IsPlayerNoticing { get; private set; }
        public bool IsPlayerStaring { get; private set; }
        public bool IsPlayerInCloseProximity { get; private set; }
        public float NoticeHoldSeconds { get; private set; }
        public float SustainedGazeSeconds { get; private set; }
        public bool HasConfirmedSpot { get; private set; }
        public float DistanceToPlayer { get; private set; } = float.PositiveInfinity;
        public Transform PlayerTransform => _playerView != null && _playerView.PlayerTransform != null
            ? _playerView.PlayerTransform
            : (_playerView != null ? _playerView.transform : null);
        public Camera PlayerCamera => _playerCamera;

        public void SetSamplePoints(Transform[] points) => _visibilitySamplePoints = points;

        public void BindPlayer(PlayerView view, Camera cam = null)
        {
            _playerView = view;
            _playerCamera = cam != null
                ? cam
                : (view != null && view.PlayerCamera != null ? view.PlayerCamera.GetComponent<Camera>() : null);
        }

        public void ResetGaze()
        {
            IsPlayerNoticing = false;
            IsPlayerStaring = false;
            IsPlayerInCloseProximity = false;
            NoticeHoldSeconds = 0f;
            SustainedGazeSeconds = 0f;
            HasConfirmedSpot = false;
        }

        public void Tick(NemesisConfig config, float deltaTime)
        {
            if (config == null)
                return;

            ResolvePlayerIfNeeded();
            if (_playerCamera == null || !_playerCamera.gameObject.activeInHierarchy)
            {
                IsPlayerNoticing = false;
                IsPlayerStaring = false;
                IsPlayerInCloseProximity = false;
                DecayGaze(config.GazeDecayRate, deltaTime);
                HasConfirmedSpot = NoticeHoldSeconds >= config.GazeNoticeConfirmSeconds;
                return;
            }

            Vector3 camPos = _playerCamera.transform.position;
            Vector3 camForward = _playerCamera.transform.forward;
            DistanceToPlayer = Vector3.Distance(camPos, transform.position);

            IsPlayerInCloseProximity = EvaluateCloseProximity(camPos, config);

            if (DistanceToPlayer > config.GazeDetectionMaxDistance)
            {
                IsPlayerNoticing = false;
                IsPlayerStaring = false;
                DecayGaze(config.GazeDecayRate, deltaTime);
                HasConfirmedSpot = NoticeHoldSeconds >= config.GazeNoticeConfirmSeconds;
                return;
            }

            EvaluateLineOfSightAndAngles(
                camPos,
                camForward,
                config.GazeNoticeHalfAngle,
                config.GazeFocusHalfAngle,
                config.ObstructionMask,
                out bool noticed,
                out bool stared);

            IsPlayerNoticing = noticed;
            IsPlayerStaring = stared;

            if (noticed)
                NoticeHoldSeconds += deltaTime;
            else
                NoticeHoldSeconds = Mathf.Max(0f, NoticeHoldSeconds - config.GazeDecayRate * 2f * deltaTime);

            HasConfirmedSpot = NoticeHoldSeconds >= config.GazeNoticeConfirmSeconds;

            if (stared)
                SustainedGazeSeconds += deltaTime;
            else
                DecayGaze(config.GazeDecayRate, deltaTime);
        }

        /// <summary>
        /// Pure geometric evaluation helper (also usable directly in EditMode unit tests).
        /// </summary>
        public static bool IsPointWithinCone(Vector3 viewerPos, Vector3 viewerForward, Vector3 targetPos, float halfAngleDeg, float maxDistance)
        {
            Vector3 toTarget = targetPos - viewerPos;
            float distSq = toTarget.sqrMagnitude;
            if (distSq < 0.0001f || distSq > maxDistance * maxDistance)
                return false;

            float angle = Vector3.Angle(viewerForward, toTarget);
            return angle <= halfAngleDeg;
        }

        private void EvaluateLineOfSightAndAngles(
            Vector3 camPos,
            Vector3 camForward,
            float noticeHalfAngle,
            float focusHalfAngle,
            LayerMask obstructionMask,
            out bool noticed,
            out bool stared)
        {
            noticed = false;
            stared = false;

            if (_visibilitySamplePoints != null && _visibilitySamplePoints.Length > 0)
            {
                for (int i = 0; i < _visibilitySamplePoints.Length; i++)
                {
                    Transform pt = _visibilitySamplePoints[i];
                    if (pt == null)
                        continue;

                    CheckSinglePoint(camPos, camForward, pt.position, noticeHalfAngle, focusHalfAngle, obstructionMask, ref noticed, ref stared);
                    if (stared)
                        return;
                }
            }
            else
            {
                // Fallback sample points (chest + head heights) when no explicit sample transforms are assigned.
                CheckSinglePoint(camPos, camForward, transform.position + Vector3.up * 1.45f, noticeHalfAngle, focusHalfAngle, obstructionMask, ref noticed, ref stared);
                if (!stared)
                    CheckSinglePoint(camPos, camForward, transform.position + Vector3.up * 2.05f, noticeHalfAngle, focusHalfAngle, obstructionMask, ref noticed, ref stared);
            }

            // Dynamic vertical body-capsule point closest to the player's camera ray:
            // prevents point-blank blindness when the player stands 1-2m away looking straight at Nemesis's torso
            // between the discrete chest and head bone markers.
            if (!stared)
            {
                Vector3 closestBodyPoint = GetClosestPointOnBodySegmentToRay(
                    camPos,
                    camForward,
                    transform.position + Vector3.up * 0.85f,
                    transform.position + Vector3.up * 2.10f);
                CheckSinglePoint(camPos, camForward, closestBodyPoint, noticeHalfAngle, focusHalfAngle, obstructionMask, ref noticed, ref stared);
            }
        }

        private void CheckSinglePoint(
            Vector3 camPos,
            Vector3 camForward,
            Vector3 samplePos,
            float noticeHalfAngle,
            float focusHalfAngle,
            LayerMask obstructionMask,
            ref bool noticed,
            ref bool stared)
        {
            Vector3 toPoint = samplePos - camPos;
            float dist = toPoint.magnitude;
            if (dist < 0.01f)
                return;

            // Apparent angular half-width of Nemesis's physical chassis (0.42m radius):
            // negligible at stalking range (+1.6 deg at 15m), prevents false cone miss at point-blank (<3m).
            float bodyBoostDeg = Mathf.Atan(BodyAngularRadiusMeters / Mathf.Max(0.35f, dist)) * Mathf.Rad2Deg;
            float effectiveNoticeAngle = noticeHalfAngle + bodyBoostDeg;
            float effectiveFocusAngle = focusHalfAngle + bodyBoostDeg;

            float angle = Vector3.Angle(camForward, toPoint / dist);
            if (angle > effectiveNoticeAngle)
                return;

            if (!HasClearSegmentToPoint(camPos, samplePos, obstructionMask))
                return;

            noticed = true;
            if (angle <= effectiveFocusAngle)
                stared = true;
        }

        private bool EvaluateCloseProximity(Vector3 camPos, NemesisConfig config)
        {
            float closeRadius = config.CloseProximityFlashDistance;
            if (closeRadius <= 0.01f)
                return false;

            Transform player = PlayerTransform;
            Vector3 playerPos = player != null ? player.position : camPos;

            float dx = playerPos.x - transform.position.x;
            float dz = playerPos.z - transform.position.z;
            if (dx * dx + dz * dz > closeRadius * closeRadius)
                return false;

            // Do not false-trigger when player is on a different floor directly above/below Nemesis
            if (Mathf.Abs(playerPos.y - transform.position.y) > CloseProximityMaxVerticalDelta)
                return false;

            // Require clear unobstructed line of sight to chest or head so walking behind a solid wall does not trigger
            Vector3 chestPos = transform.position + Vector3.up * 1.45f;
            Vector3 headPos = transform.position + Vector3.up * Mathf.Max(1.6f, config.HeadEyeHeight);
            return HasClearSegmentToPoint(camPos, chestPos, config.ObstructionMask) ||
                   HasClearSegmentToPoint(camPos, headPos, config.ObstructionMask);
        }

        private bool HasClearSegmentToPoint(Vector3 from, Vector3 to, LayerMask obstructionMask)
        {
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.01f)
                return true;

            if (Physics.Raycast(from, delta / dist, out RaycastHit hit, dist, obstructionMask, QueryTriggerInteraction.Ignore))
            {
                Transform playerRoot = PlayerTransform;
                bool hitSelf = hit.transform.IsChildOf(transform);
                bool hitPlayer = playerRoot != null && hit.transform.IsChildOf(playerRoot);
                if (!hitSelf && !hitPlayer)
                    return false;
            }

            return true;
        }

        private static Vector3 GetClosestPointOnBodySegmentToRay(Vector3 rayOrigin, Vector3 rayDir, Vector3 segA, Vector3 segB)
        {
            Vector3 seg = segB - segA;
            float segLenSq = seg.sqrMagnitude;
            if (segLenSq < 0.0001f)
                return segA;

            Vector3 r = segA - rayOrigin;
            float b = Vector3.Dot(seg, rayDir);
            float c = Vector3.Dot(seg, r);
            float f = Vector3.Dot(rayDir, r);
            float denom = segLenSq - b * b;

            float s;
            if (denom > 0.0001f)
            {
                s = Mathf.Clamp01((b * f - c) / denom);
            }
            else
            {
                s = 0.5f;
            }

            return segA + seg * s;
        }

        private void DecayGaze(float decayRate, float deltaTime)
        {
            if (NoticeHoldSeconds > 0f && !IsPlayerNoticing)
                NoticeHoldSeconds = Mathf.Max(0f, NoticeHoldSeconds - decayRate * 2f * deltaTime);

            if (SustainedGazeSeconds <= 0f)
                return;

            SustainedGazeSeconds = Mathf.Max(0f, SustainedGazeSeconds - decayRate * deltaTime);
        }

        private void ResolvePlayerIfNeeded()
        {
            if (_playerView != null && _playerCamera != null)
                return;

            if (Time.unscaledTime < _nextResolveAt)
                return;

            _nextResolveAt = Time.unscaledTime + 0.5f;
            if (_playerView == null)
                _playerView = FindFirstObjectByType<PlayerView>();

            if (_playerView != null && _playerView.PlayerCamera != null)
                _playerCamera = _playerView.PlayerCamera.GetComponent<Camera>();
        }
    }
}
