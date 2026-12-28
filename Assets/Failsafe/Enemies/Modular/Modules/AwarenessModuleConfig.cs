using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class AwarenessModuleConfig : EnemyModuleConfig
    {
        [Min(0f)] public float FillSpeed = 80f;
        [Min(0f)] public float DecaySpeed = 10f;
        [Min(0f)] public float DecayDelay = 2f;

        [Header("Thresholds")]
        [Range(0f, 100f)] public float AlertThreshold = 30f;
        [Range(0f, 100f)] public float ChaseThreshold = 100f;
        [Range(0f, 100f)] public float ChaseExitThreshold = 30f;

        public override int InstallOrder => 0;
        public override string DisplayName => "Awareness Meter";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            var settings = new AwarenessSettings(
                FillSpeed,
                DecaySpeed,
                DecayDelay,
                AlertThreshold,
                ChaseThreshold,
                ChaseExitThreshold);

            var meter = new AwarenessMeter(context.Sensors, settings);
            context.RegisterService(meter);
            context.RegisterTickable(meter);
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (ChaseThreshold < AlertThreshold)
                issues.Add($"{DisplayName}: ChaseThreshold ({ChaseThreshold}) should be >= AlertThreshold ({AlertThreshold}).");

            if (!archetype.HasModule<VisionSensorModuleConfig>() && !archetype.HasModule<HearingSensorModuleConfig>())
                issues.Add($"{DisplayName}: No VisionSensor or HearingSensor module configured; awareness will never fill.");
        }
    }
}
