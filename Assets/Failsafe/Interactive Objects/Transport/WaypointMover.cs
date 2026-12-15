using System;
using UnityEngine;

namespace Failsafe.Transport
{
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class WaypointMover : MonoBehaviour
    {
        [SerializeField] private Transform[] _points = Array.Empty<Transform>();
        [SerializeField, Min(0.01f)] private float _maxSpeed = 12f;
        [SerializeField, Min(0.01f)] private float _acceleration = 4f;

        private Rigidbody _body;
        private int _destination;
        private int _segment;
        private int _direction;
        private float _length;
        private float _segmentStart;
        private float _elapsed;
        private float _ramp;
        private float _duration;
        private float _peakSpeed;

        public event Action<int> Reached;
        public int CurrentPoint { get; private set; }
        public int PointCount => _points.Length;
        public Vector3 GetPointPosition(int index) => _points[index].position;
        public bool IsMoving { get; private set; }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            if (!_body.isKinematic || _points.Length < 2 ||
                Array.Exists(_points, point => point == null || point.IsChildOf(transform)))
            {
                Debug.LogError("Use a kinematic body and at least two waypoints outside the moving hierarchy.", this);
                enabled = false;
                return;
            }

            transform.position = _points[0].position;
            _body.position = transform.position;
        }

        public bool TryMoveTo(int index)
        {
            if (!isActiveAndEnabled || _body == null || IsMoving || index == CurrentPoint ||
                index < 0 || index >= _points.Length)
                return false;

            _destination = index;
            _direction = index > CurrentPoint ? 1 : -1;
            _segment = CurrentPoint;
            _length = 0f;
            for (int i = CurrentPoint; i != index; i += _direction)
                _length += SegmentLength(i);

            // Accelerate once over the whole trip. Short routes have no cruising phase.
            float acceleration = Mathf.Max(0.01f, _acceleration);
            _peakSpeed = Mathf.Min(Mathf.Max(0.01f, _maxSpeed), Mathf.Sqrt(_length * acceleration));
            _ramp = _peakSpeed / acceleration;
            _duration = _peakSpeed > 0f ? _length / _peakSpeed + _ramp : 0f;
            _elapsed = _segmentStart = 0f;
            IsMoving = true;
            return true;
        }

        public bool TrySetRoute(Transform[] points)
        {
            if (!isActiveAndEnabled || _body == null || IsMoving || points == null || points.Length < 2 ||
                Array.Exists(points, point => point == null || point.IsChildOf(transform)))
                return false;

            _points = points;
            CurrentPoint = 0;
            Transform start = points[0];
            // Teleport the stopped body without interpolating across the level.
            _body.position = start.position;
            _body.rotation = start.rotation;
            transform.SetPositionAndRotation(start.position, start.rotation);
            return true;
        }

        private float SegmentLength(int index) =>
            Vector3.Distance(_points[index].position, _points[index + _direction].position);

        private void FixedUpdate()
        {
            if (!IsMoving)
                return;

            // Wait for physics to apply the last MovePosition before opening doors.
            if (_elapsed >= _duration)
            {
                IsMoving = false;
                CurrentPoint = _destination;
                Reached?.Invoke(CurrentPoint);
                return;
            }

            _elapsed = Mathf.Min(_elapsed + Time.fixedDeltaTime, _duration);
            if (_elapsed >= _duration)
            {
                _body.MovePosition(_points[_destination].position);
                return;
            }

            float remaining = _duration - _elapsed;
            float distance = _peakSpeed * (_elapsed - 0.5f * _ramp);
            if (_elapsed < _ramp)
                distance = 0.5f * _peakSpeed * _elapsed * _elapsed / _ramp;
            else if (remaining < _ramp)
                distance = _length - 0.5f * _peakSpeed * remaining * remaining / _ramp;

            float length = SegmentLength(_segment);
            while (_segment + _direction != _destination && distance >= _segmentStart + length)
            {
                _segmentStart += length;
                _segment += _direction;
                length = SegmentLength(_segment);
            }

            float t = length > 0f ? (distance - _segmentStart) / length : 1f;
            _body.MovePosition(Vector3.Lerp(_points[_segment].position,
                _points[_segment + _direction].position, t));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            for (int i = 0; i < _points.Length; i++)
            {
                if (_points[i] == null) continue;
                Gizmos.DrawWireSphere(_points[i].position, 0.25f);
                if (i > 0 && _points[i - 1] != null)
                    Gizmos.DrawLine(_points[i - 1].position, _points[i].position);
            }
        }
    }
}
