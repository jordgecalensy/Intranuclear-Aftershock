using UnityEngine;

namespace Failsafe.Transport
{
    [DisallowMultipleComponent]
    public sealed class SlidingDoorPair : MonoBehaviour
    {
        [SerializeField] private Transform _first;
        [SerializeField] private Transform _second;
        [SerializeField] private BoxCollider _closedBarrier;
        [Tooltip("Travel of the first leaf in parent space. The second moves in the opposite direction.")]
        [SerializeField] private Vector3 _travel = Vector3.left;
        [SerializeField, Min(0.01f)] private float _duration = 0.9f;

        private Vector3 _firstClosed;
        private Vector3 _secondClosed;
        private float _progress;
        private bool _opening;

        public bool IsClosed => !_opening && _progress <= 0f;
        public bool IsOpen => _opening && _progress >= 1f;
        public bool Locked { get; set; }

        private void Awake()
        {
            if (_first == null || _second == null || _first == _second || _first.parent != _second.parent)
            {
                Debug.LogError("Assign two door leaves with the same parent.", this);
                enabled = false;
                return;
            }

            _firstClosed = _first.localPosition;
            _secondClosed = _second.localPosition;
            SetBarrier(true);
        }

        public void Open()
        {
            if (Locked) return;
            SetBarrier(false);
            _opening = true;
        }

        public void Close()
        {
            _opening = false;
            if (IsClosed) SetBarrier(true);
        }

        private void SetBarrier(bool closed)
        {
            if (_closedBarrier != null)
                _closedBarrier.enabled = closed;
        }

        internal void ResetClosed()
        {
            Locked = true;
            _opening = false;
            _progress = 0f;
            _first.localPosition = _firstClosed;
            _second.localPosition = _secondClosed;
            SetBarrier(true);
        }

        private void FixedUpdate()
        {
            if (IsClosed || IsOpen)
                return;

            _progress = Mathf.MoveTowards(_progress, _opening ? 1f : 0f,
                Time.fixedDeltaTime / Mathf.Max(0.01f, _duration));
            Vector3 offset = _travel * Mathf.SmoothStep(0f, 1f, _progress);
            _first.localPosition = _firstClosed + offset;
            _second.localPosition = _secondClosed - offset;
            if (IsClosed) SetBarrier(true);
        }

        // Optional for models with flat hierarchies. Keep the mesh and collider on one moving pivot.
        internal bool BindVisuals(Transform model, string firstPath, string secondPath)
        {
            if (model == null || string.IsNullOrEmpty(firstPath) || string.IsNullOrEmpty(secondPath))
                return false;

            Transform first = model.Find(firstPath);
            Transform second = model.Find(secondPath);
            if (first == null || second == null || first == second || _first == null || _second == null)
                return false;

            first.SetParent(_first, true);
            second.SetParent(_second, true);
            return true;
        }
    }
}
