using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class HearingSensorModuleConfig : EnemyModuleConfig
    {
        [Header("Calm Hearing")]
        [Min(0f)] public float OriginDistanceHearing = 10f;
        [Min(0f)] public float MinSoundStrength = 0.5f;
        [Min(0.01f)] public float MaxSoundStrength = 10f;
        [Min(0f)] public float HearFocusTime = 1f;

        [Header("Alert Hearing")]
        [Min(0f)] public float AlertDistanceHearing = 20f;
        [Min(0f)] public float AlertMinSoundStrength = 0.1f;
        [Min(0f)] public float AlertHearFocusTime = 0.2f;

        public override int InstallOrder => 10;
        public override string DisplayName => "Hearing Sensor";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            void Apply(bool alertMode)
            {
                float distance = alertMode ? AlertDistanceHearing : OriginDistanceHearing;
                float minStrength = alertMode ? AlertMinSoundStrength : MinSoundStrength;
                float focus = alertMode ? AlertHearFocusTime : HearFocusTime;

                for (int i = 0; i < context.Sensors.Length; i++)
                {
                    if (context.Sensors[i] is NoiseSensor noise)
                    {
                        noise.SetDistance(distance);
                        noise.SetMinMaxStrength(minStrength, MaxSoundStrength);
                        noise.SetFocusingTime(focus);
                    }
                }
            }

            Apply(false);
            if (context.TryGetService(out AwarenessMeter meter))
                meter.RegisterSensorModeApplier(Apply);
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (prefabRoot != null && prefabRoot.GetComponent<NoiseSensor>() == null)
                issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' is missing a NoiseSensor component.");
        }
    }
}
