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
        [SerializeField] private Transform[] _visibilitySamplePoints;

        private PlayerView _playerView;
        private Camera _playerCamera;
        private float _nextResolveAt;

        public bool IsPlayerNoticing { get; private set; }
        public bool IsPlayerStaring { get; private set; }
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
                DecayGaze(config.GazeDecayRate, deltaTime);
                HasConfirmedSpot = NoticeHoldSeconds >= config.GazeNoticeConfirmSeconds;
                return;
            }

            Vector3 camPos = _playerCamera.transform.position;
            Vector3 camForward = _playerCamera.transform.forward;
            DistanceToPlayer = Vector3.Distance(camPos, transform.position);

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

                return;
            }

            // Fallback sample points (chest + head heights) when no explicit sample transforms are assigned.
            CheckSinglePoint(camPos, camForward, transform.position + Vector3.up * 1.45f, noticeHalfAngle, focusHalfAngle, obstructionMask, ref noticed, ref stared);
            if (!stared)
                CheckSinglePoint(camPos, camForward, transform.position + Vector3.up * 2.05f, noticeHalfAngle, focusHalfAngle, obstructionMask, ref noticed, ref stared);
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

            float angle = Vector3.Angle(camForward, toPoint / dist);
            if (angle > noticeHalfAngle)
                return;

            if (Physics.Raycast(camPos, toPoint / dist, out RaycastHit hit, dist, obstructionMask, QueryTriggerInteraction.Ignore))
            {
                Transform playerRoot = PlayerTransform;
                bool hitSelf = hit.transform.IsChildOf(transform);
                bool hitPlayer = playerRoot != null && hit.transform.IsChildOf(playerRoot);
                if (!hitSelf && !hitPlayer)
                    return;
            }

            noticed = true;
            if (angle <= focusHalfAngle)
                stared = true;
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
