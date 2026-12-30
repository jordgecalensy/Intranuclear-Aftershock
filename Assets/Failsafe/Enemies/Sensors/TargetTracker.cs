using UnityEngine;

namespace Failsafe.Enemies.Sensors
{
    /// <summary>
    /// Unified target readout across any subset of active sensors (vision-only, hearing-only, or hybrid).
    /// Feeds combat and chasing states without hardcoding concrete sensor types.
    /// </summary>
    public sealed class TargetTracker
    {
        private readonly Sensor[] _sensors;
        private readonly Transform _owner;
        private readonly EnemyMemory _memory;

        public bool HasVisualTarget { get; private set; }
        public bool HasAnyTarget { get; private set; }
        public Sensor ActiveSensor { get; private set; }
        public Transform VisualTargetRoot { get; private set; }
        public Transform VisualAimPoint { get; private set; }
        public Vector3 TargetNavigationPosition { get; private set; }
        public Vector3 TargetAimPosition { get; private set; }
        public float DistanceToNavigationTarget { get; private set; } = float.PositiveInfinity;
        public float DistanceToAimTarget { get; private set; } = float.PositiveInfinity;

        public TargetTracker(Sensor[] sensors, Transform owner, EnemyMemory memory = null)
        {
            _sensors = sensors ?? System.Array.Empty<Sensor>();
            _owner = owner;
            _memory = memory;
        }

        public void Refresh()
        {
            HasVisualTarget = false;
            HasAnyTarget = false;
            ActiveSensor = null;
            VisualTargetRoot = null;
            VisualAimPoint = null;
            DistanceToNavigationTarget = float.PositiveInfinity;
            DistanceToAimTarget = float.PositiveInfinity;

            Sensor bestNonVisual = null;
            Vector3 bestNonVisualPosition = default;
            float bestNonVisualStrength = 0f;

            for (int i = 0; i < _sensors.Length; i++)
            {
                Sensor sensor = _sensors[i];
                if (sensor == null || !sensor.IsActivated())
                    continue;

                Vector3? signalPos = sensor.SignalSourcePosition;
                if (!signalPos.HasValue)
                    continue;

                if (sensor is VisualSensor visual)
                {
                    HasVisualTarget = true;
                    HasAnyTarget = true;
                    ActiveSensor = visual;
                    VisualTargetRoot = visual.Target;
                    VisualAimPoint = visual.GetBestVisiblePointWithChestOverride();
                    TargetAimPosition = VisualAimPoint != null ? VisualAimPoint.position : signalPos.Value;
                    TargetNavigationPosition = VisualTargetRoot != null ? VisualTargetRoot.position : signalPos.Value;
                    UpdateDistancesAndMemory();
                    return;
                }

                if (sensor.SignalStrength > bestNonVisualStrength)
                {
                    bestNonVisualStrength = sensor.SignalStrength;
                    bestNonVisual = sensor;
                    bestNonVisualPosition = signalPos.Value;
                }
            }

            if (bestNonVisual != null)
            {
                HasAnyTarget = true;
                ActiveSensor = bestNonVisual;
                TargetNavigationPosition = bestNonVisualPosition;
                TargetAimPosition = bestNonVisualPosition;
                UpdateDistancesAndMemory();
            }
        }

        public bool TryGetAttackTarget(
            bool requireVision,
            out Vector3 navigationPosition,
            out Vector3 aimPosition,
            out Transform targetRoot)
        {
            if (requireVision)
            {
                if (HasVisualTarget)
                {
                    navigationPosition = TargetNavigationPosition;
                    aimPosition = TargetAimPosition;
                    targetRoot = VisualTargetRoot;
                    return true;
                }

                navigationPosition = default;
                aimPosition = default;
                targetRoot = null;
                return false;
            }

            if (HasAnyTarget)
            {
                navigationPosition = TargetNavigationPosition;
                aimPosition = TargetAimPosition;
                targetRoot = VisualTargetRoot;
                return true;
            }

            navigationPosition = default;
            aimPosition = default;
            targetRoot = null;
            return false;
        }

        private void UpdateDistancesAndMemory()
        {
            if (_owner != null)
            {
                Vector3 ownerPos = _owner.position;
                DistanceToNavigationTarget = Vector3.Distance(ownerPos, TargetNavigationPosition);
                DistanceToAimTarget = Vector3.Distance(ownerPos, TargetAimPosition);
                _memory?.SetLastKnownPlayerPosition(
                    TargetNavigationPosition,
                    (TargetNavigationPosition - ownerPos).normalized);
            }
            else
            {
                _memory?.SetLastKnownPlayerPosition(TargetNavigationPosition, Vector3.forward);
            }
        }
    }
}
