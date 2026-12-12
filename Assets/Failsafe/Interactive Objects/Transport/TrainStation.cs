using Failsafe.Player;
using Failsafe.Player.View;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.MainMenuNew;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Transport
{
    [RequireComponent(typeof(BoxCollider))]
    [DisallowMultipleComponent]
    public sealed class TrainStation : MonoBehaviour
    {
        [SerializeField] private string _stationId;
        [SerializeField] private TrainController _train;
        [SerializeField] private Transform[] _exitRoute;
        [SerializeField] private bool _startOnBoard;
        [SerializeField] private Vector3 _returnSpawn = new(0f, 0.06f, 0f);
        [SerializeField] private UnityEvent _onRideCompleted = new();

        [Header("Loading screen")]
        [SerializeField, Min(0f)] private float _fadeSeconds = 0.85f;
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private Texture2D _background;
        [SerializeField] private Texture2D _glitch;
        [SerializeField] private Texture2D _scanlines;
        [SerializeField] private LoadingTipPool _tips;
        private bool _exitCalled;
        private CharacterController _waitingPlayer;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnEnable()
        {
            if (_train == null || _exitRoute == null || _exitRoute.Length < 3 ||
                string.IsNullOrWhiteSpace(_stationId))
            {
                Debug.LogError("Assign a train, an exit route and a station ID.", this);
                enabled = false;
                return;
            }
            _train.Departing += OnDeparture;
        }

        private void Start()
        {
            // A transfer across scenes handles its own spawn after restoring the passenger.
            if (!_startOnBoard || FindAnyObjectByType<TrainRideTransition>() != null)
                return;

            var scope = LifetimeScope.Find<PlayerLifetimeScope>(gameObject.scene);
            if (scope == null || scope.Container == null)
            {
                Debug.LogError("Cannot start the train ride without the scene player.", this);
                return;
            }

            if (scope.Container.Resolve<IRunSaveService>().IsRestoring)
                return;

            var player = scope.Container.Resolve<PlayerView>().CharacterController;
            TrainController train = PrepareReturn(out Pose spawn);
            if (player == null || !player.enabled || !train.isActiveAndEnabled)
            {
                Debug.LogError("The starting train and player controller must be active.", this);
                return;
            }

            var original = new Pose(player.transform.position, player.transform.rotation);
            PlacePlayer(player, spawn);
            if (!train.BoardPassenger(player))
            {
                PlacePlayer(player, original);
                Debug.LogError("Starting position is outside the train cabin.", this);
                return;
            }

            train.Arrive();
            if (train.State != TrainController.Phase.Arriving)
            {
                train.ReleasePassenger();
                PlacePlayer(player, original);
                Debug.LogError("Starting train could not move to its platform.", this);
            }
        }

        private static void PlacePlayer(CharacterController player, Pose pose)
        {
            player.enabled = false;
            player.transform.SetPositionAndRotation(pose.position, pose.rotation);
            player.enabled = true;
        }

        private void OnDisable()
        {
            _waitingPlayer = null;
            if (_train != null)
                _train.Departing -= OnDeparture;
        }

        private void OnTriggerEnter(Collider other) => TryCallTrain(other);
        private void OnTriggerStay(Collider other) => TryCallTrain(other);

        private void TryCallTrain(Collider other)
        {
            if (_exitCalled || _waitingPlayer != null || !isActiveAndEnabled)
                return;

            var player = other.GetComponentInParent<CharacterController>();
            if (player == null || !player.enabled || player.GetComponentInParent<PlayerLifetimeScope>() == null)
                return;

            _waitingPlayer = player;
        }

        private void FixedUpdate()
        {
            // Keep an early call queued until the same train has cleared the first platform.
            if (_waitingPlayer == null || !_waitingPlayer.enabled ||
                (_train.State != TrainController.Phase.Waiting && _train.State != TrainController.Phase.Finished))
                return;

            _exitCalled = _train.CallToExit(_exitRoute);
            _waitingPlayer = null;
        }

        private void OnDeparture()
        {
            LifetimeScope scope = LifetimeScope.Find<PlayerLifetimeScope>(gameObject.scene);
            if (scope != null && _train.BoardPassenger(scope.Container.Resolve<PlayerView>().CharacterController))
                TrainRideTransition.Begin(this, _train, scope, _stationId, _fadeSeconds);
        }

        internal MainMenuScreens.LoadingPanel CreateLoadingPanel(Transform canvas) =>
            new(canvas, _font, _glitch, _background, _scanlines, _tips);

        internal static TrainStation FindDestination(string id, UnityEngine.SceneManagement.Scene scene)
        {
            foreach (TrainStation station in FindObjectsByType<TrainStation>(FindObjectsSortMode.None))
                if (station.gameObject.scene == scene && station._stationId == id)
                    return station;
            return null;
        }

        internal TrainController PrepareReturn(out Pose spawn)
        {
            _train.gameObject.SetActive(true);
            Transform car = _train.transform;
            spawn = new Pose(car.TransformPoint(_returnSpawn), Quaternion.LookRotation(car.right, car.up));
            return _train;
        }

        internal void NotifyRideCompleted() => _onRideCompleted.Invoke();
    }
}
