using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class VisionSensorModuleConfig : EnemyModuleConfig
    {
        [Header("Calm Vision")]
        [Min(0f)] public float OriginDistanceSight = 20f;
        [Range(0f, 180f)] public float OriginAngleView = 45f;
        [Min(0f)] public float VisualFocusTime = 1f;

        [Header("Alert Vision")]
        [Min(0f)] public float AlertDistanceSight = 30f;
        [Range(0f, 180f)] public float AlertAngleView = 65f;
        [Min(0f)] public float AlertVisualFocusTime = 0.2f;

        public override int InstallOrder => 10;
        public override string DisplayName => "Vision Sensor";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            void Apply(bool alertMode)
            {
                float distance = alertMode ? AlertDistanceSight : OriginDistanceSight;
                float angle = alertMode ? AlertAngleView : OriginAngleView;
                float focus = alertMode ? AlertVisualFocusTime : VisualFocusTime;

                for (int i = 0; i < context.Sensors.Length; i++)
                {
                    if (context.Sensors[i] is VisualSensor visual)
                    {
                        visual.SetDistance(distance);
                        visual.SetAngle(angle);
                        visual.SetFocusingTime(focus);
                    }
                }
            }

            Apply(false);
            if (context.TryGetService(out AwarenessMeter meter))
                meter.RegisterSensorModeApplier(Apply);
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (prefabRoot != null && prefabRoot.GetComponent<VisualSensor>() == null)
                issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' is missing a VisualSensor component.");
        }
    }
}
