using System;
using System.Collections;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;
using UnityEngine.Events;

namespace Failsafe.Transport
{
    [RequireComponent(typeof(WaypointMover))]
    [DisallowMultipleComponent]
    public sealed class TrainController : MonoBehaviour
    {
        [Serializable]
        private struct Door
        {
            public SlidingDoorPair Pair;
            public bool OpensAtStation;
            public bool OpensAtExit;
            [Tooltip("Optional paths relative to the imported model. Leave empty for preassembled doors.")]
            public string FirstMesh;
            public string SecondMesh;
        }

        public enum Phase { Waiting, Arriving, Opening, Boarding, Closing, Departing, Finished }

        [SerializeField] private Transform _model;
        [SerializeField] private Door[] _doors = Array.Empty<Door>();
        [SerializeField, Min(1)] private int _stationPoint = 1;
        [SerializeField] private bool _arriveOnStart;
        [SerializeField] private bool _departAutomatically = true;
        [SerializeField, Min(0f)] private float _boardingSeconds = 90f;
        [SerializeField] private EventReference _arrivalSound;
        [SerializeField] private BoxCollider[] _cabins = Array.Empty<BoxCollider>();
        [SerializeField] private UnityEvent _onStopped = new();
        [SerializeField] private UnityEvent _onBoarding = new();
        [SerializeField] private UnityEvent _onDeparture = new();
        [SerializeField] private UnityEvent _onFinished = new();

        private static readonly HashSet<TrainController> ActiveTrains = new();
        private WaypointMover _mover;
        private Rigidbody _body;
        private CharacterController _passenger;
        private Coroutine _ride;
        private float _departureTime;
        private bool _onExitRoute;
        public Phase State { get; private set; }
        public event Action Departing;

        public bool BoardPassenger(CharacterController player)
        {
            if (player == null || !player.enabled || !isActiveAndEnabled || _passenger != null)
                return false;

            Vector3 center = player.transform.TransformPoint(player.center);
            foreach (BoxCollider cabin in _cabins)
            {
                if (cabin == null || !cabin.enabled || !cabin.gameObject.activeInHierarchy)
                    continue;

                Vector3 local = cabin.transform.InverseTransformPoint(center);
                if (!new Bounds(cabin.center, cabin.size).Contains(local))
                    continue;

                _passenger = player;
                _ride = StartCoroutine(CarryPassenger(cabin));
                return true;
            }
            return false;
        }

        public bool IsCarrying(Transform target) =>
            _passenger != null && target.IsChildOf(_passenger.transform);

        public static bool IsOnTrain(CharacterController player)
        {
            if (player == null || ActiveTrains.Count == 0)
                return false;

            Vector3 center = player.transform.TransformPoint(player.center);
            Vector3 scale = player.transform.lossyScale;
            float radius = player.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            foreach (TrainController train in ActiveTrains)
            {
                if (train._passenger == player)
                    return true;

                // At a stop the passenger can walk out or board again without being carried.
                foreach (BoxCollider cabin in train._cabins)
                {
                    if (cabin == null || !cabin.enabled || !cabin.gameObject.activeInHierarchy)
                        continue;

                    if ((cabin.ClosestPoint(center) - center).sqrMagnitude <= radius * radius)
                        return true;
                }
            }

            // The floor extends beyond the cabin trigger at the door sill.
            return Physics.Raycast(center, Vector3.down, out RaycastHit hit,
                       player.height * Mathf.Abs(scale.y) * 0.5f + player.skinWidth,
                       Physics.DefaultRaycastLayers & ~(1 << player.gameObject.layer), QueryTriggerInteraction.Ignore)
                   && hit.rigidbody != null && hit.rigidbody.TryGetComponent<TrainController>(out _);
        }

        private IEnumerator CarryPassenger(BoxCollider cabin)
        {
            var afterPhysics = new WaitForFixedUpdate();
            Vector3 previous = _body.position;
            while (_passenger != null)
            {
                // MovePosition is committed by PhysX. Use the actual step, including
                // the last braking step, separately from the player's own Move.
                yield return afterPhysics;
                if (_passenger == null || cabin == null)
                    yield break;

                Vector3 current = _body.position;
                Vector3 displacement = current - previous;
                previous = current;
                if (displacement == Vector3.zero || !_passenger.enabled)
                    continue;

                _passenger.Move(displacement);
                KeepInsideCabin(cabin, _passenger);
            }
        }

        private static void KeepInsideCabin(BoxCollider cabin, CharacterController player)
        {
            Transform frame = cabin.transform;
            Transform passenger = player.transform;
            Vector3 center = frame.InverseTransformPoint(passenger.TransformPoint(player.center));
            Vector3 localScale = frame.lossyScale;
            Vector3 scale = passenger.lossyScale;
            float radius = player.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfHeight = Mathf.Max(radius, player.height * Mathf.Abs(scale.y) * 0.5f);
            Bounds bounds = new Bounds(cabin.center, cabin.size);
            Vector3 inside = center;
            float rx = radius / Mathf.Abs(localScale.x);
            float rz = radius / Mathf.Abs(localScale.z);
            inside.x = Mathf.Clamp(center.x, bounds.min.x + rx, bounds.max.x - rx);
            inside.z = Mathf.Clamp(center.z, bounds.min.z + rz, bounds.max.z - rz);
            float floor = bounds.min.y + halfHeight / Mathf.Abs(localScale.y);
            if (center.y < floor - player.skinWidth * Mathf.Abs(scale.y / localScale.y))
                inside.y = floor;
            if (inside != center)
                passenger.position += frame.TransformVector(inside - center);
        }

        public void ReleasePassenger()
        {
            if (_ride != null)
                StopCoroutine(_ride);
            _ride = null;
            _passenger = null;
        }

        private void OnEnable() => ActiveTrains.Add(this);

        private void OnDisable()
        {
            ActiveTrains.Remove(this);
            ReleasePassenger();
        }

        private void Awake()
        {
            _mover = GetComponent<WaypointMover>();
            _body = GetComponent<Rigidbody>();
            if (_stationPoint < 1 || _stationPoint >= _mover.PointCount - 1)
            {
                Debug.LogError("Place the station between the first and last waypoints.", this);
                enabled = false;
                return;
            }

            foreach (Door door in _doors)
            {
                bool bind = !string.IsNullOrEmpty(door.FirstMesh) || !string.IsNullOrEmpty(door.SecondMesh);
                if (door.Pair == null || (bind && !door.Pair.BindVisuals(_model, door.FirstMesh, door.SecondMesh)))
                {
                    Debug.LogError($"Invalid door assignment: {door.FirstMesh}, {door.SecondMesh}.", this);
                    enabled = false;
                    return;
                }

                door.Pair.Locked = true;
            }
        }

        private void Start()
        {
            if (_arriveOnStart)
                Arrive();
        }

        internal bool CallToExit(Transform[] route)
        {
            if (_onExitRoute || _passenger != null || !isActiveAndEnabled ||
                (State != Phase.Waiting && State != Phase.Finished) ||
                route == null || route.Length <= _stationPoint + 1)
                return false;

            if (!_mover.TrySetRoute(route))
                return false;

            foreach (Door door in _doors)
                door.Pair.ResetClosed();
            _onExitRoute = true;
            State = Phase.Waiting;
            Arrive();
            return State == Phase.Arriving;
        }

        private bool ShouldOpen(Door door) => _onExitRoute ? door.OpensAtExit : door.OpensAtStation;

        [ContextMenu("Arrive")]
        public void Arrive()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || State != Phase.Waiting)
                return;

            if (!_mover.TryMoveTo(_stationPoint))
                return;

            State = Phase.Arriving;
            if (!_arrivalSound.IsNull)
                RuntimeManager.PlayOneShot(_arrivalSound, _mover.GetPointPosition(_stationPoint));
        }

        [ContextMenu("Depart")]
        public void Depart()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || State != Phase.Boarding)
                return;

            State = Phase.Closing;
            foreach (Door door in _doors)
            {
                door.Pair.Locked = true;
                door.Pair.Close();
            }
        }

        private void FixedUpdate()
        {
            switch (State)
            {
                case Phase.Arriving when !_mover.IsMoving && _mover.CurrentPoint == _stationPoint:
                    ReleasePassenger();
                    State = Phase.Opening;
                    _departureTime = Time.fixedTime + _boardingSeconds;
                    foreach (Door door in _doors)
                    {
                        if (!ShouldOpen(door)) continue;
                        door.Pair.Locked = false;
                        door.Pair.Open();
                    }
                    _onStopped.Invoke();
                    break;

                case Phase.Opening:
                    foreach (Door door in _doors)
                        if (ShouldOpen(door) && !door.Pair.IsOpen) return;
                    State = Phase.Boarding;
                    _onBoarding.Invoke();
                    break;

                case Phase.Boarding when _departAutomatically && Time.fixedTime >= _departureTime:
                    Depart();
                    break;

                case Phase.Closing:
                    foreach (Door door in _doors)
                        if (!door.Pair.IsClosed) return;
                    if (!_mover.TryMoveTo(_mover.PointCount - 1)) return;
                    State = Phase.Departing;
                    Departing?.Invoke();
                    _onDeparture.Invoke();
                    break;

                case Phase.Departing when !_mover.IsMoving && _mover.CurrentPoint == _mover.PointCount - 1:
                    ReleasePassenger();
                    State = Phase.Finished;
                    _onFinished.Invoke();
                    break;
            }
        }
    }
}
