using System;
using System.Collections.Generic;
using System.Linq;
using Failsafe.Enemies.Modular;
using UnityEngine;

namespace Failsafe.Enemies.Sensors
{
    public readonly struct AwarenessSettings
    {
        public readonly float FillSpeed;
        public readonly float DecaySpeed;
        public readonly float DecayDelay;
        public readonly float AlertThreshold;
        public readonly float ChaseThreshold;
        public readonly float ChaseExitThreshold;

        public AwarenessSettings(
            float fillSpeed,
            float decaySpeed,
            float decayDelay,
            float alertThreshold,
            float chaseThreshold,
            float chaseExitThreshold)
        {
            FillSpeed = fillSpeed;
            DecaySpeed = decaySpeed;
            DecayDelay = decayDelay;
            AlertThreshold = alertThreshold;
            ChaseThreshold = chaseThreshold;
            ChaseExitThreshold = chaseExitThreshold;
        }
    }

    public class AwarenessMeter : IEnemyTickable
    {
        [Header("Sensors")]
        private readonly Sensor[] _sensors;
        private readonly List<Action<bool>> _sensorModeAppliers = new List<Action<bool>>();

        [Header("Настройки")]
        private float _fillSpeed = 80f;
        private float _decaySpeed = 10f;
        private float _decayDelay = 2f;

        [Header("Пороги")] 
        private float _alertThreshold = 30f;
        private float _chaseThreshold = 100f;
        private float _chaseExitThreshold = 30f;
        
        [Range(0, 100)] private float _alertness;

        private readonly Enemy_ScriptableObject _enemyConfig;
        private float _decayDelayTimer;

        private bool _hasEverChased = false;
        private bool _hasLostPlayer = false;

        public float AlertnessValue => _alertness;

        public void DebugSetAlertness(float value)
        {
            _alertness = Mathf.Clamp(value, 0f, 100f);
            _decayDelayTimer = _decayDelay;
            if (_alertness >= _chaseThreshold)
            {
                _hasEverChased = true;
                _hasLostPlayer = false;
                ApplyAlertSensorParams();
            }
            else if (_alertness <= 0.01f)
            {
                _hasEverChased = false;
                _hasLostPlayer = false;
                ApplyCalmSensorParams();
            }
        }
        
        public AwarenessMeter(Sensor[] sensors, Enemy_ScriptableObject enemyConfig)
        {
            _sensors = sensors ?? Array.Empty<Sensor>();
            _enemyConfig = enemyConfig;
        }

        public AwarenessMeter(Sensor[] sensors, AwarenessSettings settings)
        {
            _sensors = sensors ?? Array.Empty<Sensor>();
            _enemyConfig = null;
            _fillSpeed = settings.FillSpeed;
            _decaySpeed = settings.DecaySpeed;
            _decayDelay = settings.DecayDelay;
            _alertThreshold = settings.AlertThreshold;
            _chaseThreshold = settings.ChaseThreshold;
            _chaseExitThreshold = settings.ChaseExitThreshold;
        }

        public void RegisterSensorModeApplier(Action<bool> applyForAlertMode)
        {
            if (applyForAlertMode != null && !_sensorModeAppliers.Contains(applyForAlertMode))
                _sensorModeAppliers.Add(applyForAlertMode);
        }

        public void Initialize()
        {
            if (_enemyConfig == null)
                return;

            _fillSpeed = _enemyConfig.FillSpeed;
            _decaySpeed = _enemyConfig.DecaySpeed;
            _decayDelay = _enemyConfig.DecayDelay;

            _alertThreshold = _enemyConfig.AlertThreshold;
            _chaseThreshold = _enemyConfig.ChaseThreshold;
            _chaseExitThreshold = _enemyConfig.ChaseExitThreshold;
        }

        public void Tick() => Update();

        public bool IsChasing()
        {
                if (_alertness >= _chaseThreshold)
                {
                    ApplyAlertSensorParams();
                    _hasEverChased = true;
                    return true;
                }

                return false;
        }

        public bool IsPlayerLost()
        {
            if (_hasEverChased && !_hasLostPlayer && _alertness <= _chaseExitThreshold)
            {
                _hasLostPlayer = true;
                return true;
            }

            return false;
        }

        public bool IsAlerted()
        {
            if (_alertness <= _alertThreshold)
            {
                return false;
            }
            else
            {
                ApplyAlertSensorParams();
                return true;
            }
            
            

        }

        public bool IsCalm()
        {
            // Если враг однажды достиг состояния погони — он не может вернуться в "спокойствие"
            if (_hasEverChased) return false;
            ApplyCalmSensorParams();
            return _alertness <= 0f;
        }

        public void Update()
        {
            if (_alertness >= _chaseThreshold)
            {
                _hasEverChased = true;
                _hasLostPlayer = false; // сбрасываем флаг "игрок потерян"
            }
            float maxSignal = 0f;
            if (_sensors.Any())
            {
                maxSignal = _sensors.Max(s => s.SignalStrength);
            }

            if (maxSignal > 0f)
            {
                _alertness += maxSignal * _fillSpeed * Time.deltaTime;
                _decayDelayTimer = _decayDelay;
            }
            else
            {
                if (_decayDelayTimer > 0f)
                    _decayDelayTimer -= Time.deltaTime;
                else
                    _alertness -= _decaySpeed * Time.deltaTime;
            }

            _alertness = Mathf.Clamp(_alertness, 0f, 100f);

            // Если враг однажды достиг состояния погони — ограничиваем минимальное значение
            if (_hasEverChased)
                _alertness = Mathf.Max(_alertness, _alertThreshold);
        }
        private void SetVisionSensorParams(float distance, float angle, float focusTime)
        {
            foreach (var sensor in _sensors)
            {
                if (sensor is VisualSensor visualSensor)
                {
                    visualSensor.SetDistance(distance);
                    visualSensor.SetAngle(angle);
                    visualSensor.SetFocusingTime(focusTime);
                }
            }
        }

        private void SetHearingSensorParams(float distance, float minSignal, float maxSignal, float focusTime)
        {
            foreach (var sensor in _sensors)
            {
                if (sensor is NoiseSensor noiseSensor)
                {
                    noiseSensor.SetDistance(distance);
                    noiseSensor.SetMinMaxStrength(minSignal, maxSignal);
                    noiseSensor.SetFocusingTime(focusTime);
                }
            }
        }
        
        public void ApplyCalmSensorParams()
        {
            if (_sensorModeAppliers.Count > 0)
            {
                for (int i = 0; i < _sensorModeAppliers.Count; i++)
                    _sensorModeAppliers[i](false);
                return;
            }

            if (_enemyConfig == null)
                return;

            SetVisionSensorParams(_enemyConfig.OriginDistanceSight, _enemyConfig.OrginAngleViev, _enemyConfig.VisualFocusTime);
            SetHearingSensorParams(_enemyConfig.OriginDistanceHearing, _enemyConfig.MinSoundStr, _enemyConfig.MaxSoundStr, _enemyConfig.HearFocusTime);
        }

        public void ApplyAlertSensorParams()
        {
            if (_sensorModeAppliers.Count > 0)
            {
                for (int i = 0; i < _sensorModeAppliers.Count; i++)
                    _sensorModeAppliers[i](true);
                return;
            }

            if (_enemyConfig == null)
                return;

            SetVisionSensorParams(_enemyConfig.AlertDistanceSight, _enemyConfig.AlertAngleViev, _enemyConfig.AlertVisualFocusTime);
            SetHearingSensorParams(_enemyConfig.AlertDistanceHearing, _enemyConfig.AlertMinSoundStr, _enemyConfig.MaxSoundStr, _enemyConfig.AlertHearFocusTime);
        }
    }
    
}
