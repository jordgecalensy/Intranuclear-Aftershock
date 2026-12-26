using System.Collections.Generic;
using Failsafe.Player.View;
using Failsafe.Scripts.EffectSystem.Targets;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.Scripts.EffectSystem
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public class ScreenFlashEffect : MonoBehaviour
    {
        private const float DuckedVolume = 0.18f;
        private const float RingFrequency = 2500f;
        private const float RingVolume = 0.035f;

        private Camera _camera;
        private Canvas _canvas;
        private Image _overlay;
        private bool _playing;
        private float _startTime;
        private float _endTime;
        private float _listenerVolume;
        private Bus _masterBus;
        private float _masterVolume;
        private bool _duckingFmod;
        private DSP _ringDsp;
        private Channel _ring;

        private void Awake() => _camera = GetComponent<Camera>();

        public void Play(float duration)
        {
            if (_camera == null)
                _camera = GetComponent<Camera>();

            if (_overlay == null)
                CreateOverlay();

            _startTime = Time.unscaledTime;
            _endTime = Mathf.Max(_endTime, _startTime + Mathf.Max(0.1f, duration));
            _overlay.color = Color.white;
            _canvas.enabled = true;
            if (_playing)
                return;

            _playing = true;
            StartAudio();
        }

        private void Update()
        {
            if (!_playing)
                return;

            float now = Time.unscaledTime;
            if (now >= _endTime || !_camera.isActiveAndEnabled || _overlay == null)
            {
                Stop();
                return;
            }

            float progress = Mathf.InverseLerp(_startTime, _endTime, now);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 1f, progress));
            _overlay.color = new Color(1f, 1f, 1f, 1f - fade);

            if (_ring.hasHandle())
            {
                float attack = Mathf.Clamp01((now - _startTime) / 0.04f);
                _ring.setVolume(_masterVolume * RingVolume * attack * (1f - fade));
            }
        }

        private void CreateOverlay()
        {
            var root = new GameObject("Flash Screen Overlay", typeof(RectTransform), typeof(Canvas));
            _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 5000;
            if (_camera != null)
                _canvas.targetDisplay = _camera.targetDisplay;

            var image = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            image.transform.SetParent(root.transform, false);
            _overlay = image.GetComponent<Image>();
            _overlay.raycastTarget = false;

            var rect = _overlay.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void StartAudio()
        {
            _listenerVolume = AudioListener.volume;
            AudioListener.volume = _listenerVolume * DuckedVolume;

            if (!RuntimeManager.IsInitialized ||
                RuntimeManager.StudioSystem.getBus("bus:/", out _masterBus) != RESULT.OK ||
                _masterBus.getVolume(out _masterVolume) != RESULT.OK)
                return;

            _duckingFmod = _masterBus.setVolume(_masterVolume * DuckedVolume) == RESULT.OK;
            _masterBus.getMute(out bool muted);
            if (muted || _masterVolume <= 0f)
                return;

            // This tone plays through FMOD Core, outside the attenuated Studio bus.
            var core = RuntimeManager.CoreSystem;
            if (core.createDSPByType(DSP_TYPE.OSCILLATOR, out _ringDsp) != RESULT.OK)
                return;

            _ringDsp.setParameterFloat((int)DSP_OSCILLATOR.RATE, RingFrequency);
            if (core.playDSP(_ringDsp, default, true, out _ring) != RESULT.OK)
                return;

            _ring.setVolume(0f);
            _ring.setPaused(false);
        }

        private void Stop()
        {
            if (!_playing)
                return;

            _playing = false;
            _endTime = 0f;
            if (_canvas != null)
                _canvas.enabled = false;

            if (Mathf.Approximately(AudioListener.volume, _listenerVolume * DuckedVolume))
                AudioListener.volume = _listenerVolume;

            if (RuntimeManager.IsInitialized)
            {
                if (_ring.hasHandle())
                    _ring.stop();
                if (_ringDsp.hasHandle())
                    _ringDsp.release();
                if (_duckingFmod && _masterBus.getVolume(out float volume) == RESULT.OK &&
                    Mathf.Approximately(volume, _masterVolume * DuckedVolume))
                    _masterBus.setVolume(_masterVolume);
            }

            _duckingFmod = false;
            _ring = default;
            _ringDsp = default;
        }

        private void OnDisable() => Stop();

        private void OnDestroy()
        {
            if (_canvas == null)
                return;

            if (Application.isPlaying)
                Destroy(_canvas.gameObject);
            else
                DestroyImmediate(_canvas.gameObject);
        }
    }

    public static class FlashbangUtility
    {
        public static bool TryFlashPlayerCamera(
            Vector3 origin,
            float radius,
            float duration,
            bool requireLineOfSight = false,
            LayerMask obstructionMask = default,
            Transform ignoreSourceRoot = null,
            float closeProximityAlwaysFlashRadius = 0f)
        {
            var player = Object.FindFirstObjectByType<PlayerView>();
            if (player == null || player.PlayerCamera == null || PlayerScreenScript.IsCameraFullScreen)
                return false;

            Camera camera = player.PlayerCamera.GetComponent<Camera>() ?? player.PlayerCamera.GetComponentInChildren<Camera>();
            if (camera == null || !camera.isActiveAndEnabled)
                return false;

            bool inView = IsPointInCameraView(camera, origin, radius);
            float distToCamera = Vector3.Distance(origin, camera.transform.position);
            bool inCloseProximity = closeProximityAlwaysFlashRadius > 0.01f && distToCamera <= closeProximityAlwaysFlashRadius;
            if (!inView && !inCloseProximity)
                return false;

            Transform playerRoot = player.PlayerTransform != null ? player.PlayerTransform : player.transform;
            if (requireLineOfSight &&
                !HasClearLineOfSight(camera.transform.position, origin, obstructionMask, playerRoot, ignoreSourceRoot))
                return false;

            if (!camera.TryGetComponent(out ScreenFlashEffect effect))
                effect = camera.gameObject.AddComponent<ScreenFlashEffect>();

            float effectiveDuration = inView ? duration : duration * 0.75f;
            effect.Play(effectiveDuration);
            return true;
        }

        private static bool HasClearLineOfSight(
            Vector3 from,
            Vector3 to,
            LayerMask obstructionMask,
            Transform playerRoot,
            Transform ignoreSourceRoot)
        {
            int mask = obstructionMask.value == 0 ? ~0 : obstructionMask.value;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.01f)
                return true;

            RaycastHit[] hits = Physics.RaycastAll(from, delta / distance, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                if (hitTransform == null)
                    continue;
                if (playerRoot != null && hitTransform.IsChildOf(playerRoot))
                    continue;
                if (ignoreSourceRoot != null && hitTransform.IsChildOf(ignoreSourceRoot))
                    continue;

                return false;
            }

            return true;
        }

        public static bool IsPointInCameraView(Camera camera, Vector3 origin, float radius)
        {
            if (camera == null)
                return false;

            if ((origin - camera.transform.position).sqrMagnitude > radius * radius)
                return false;

            Vector3 viewportPoint = camera.WorldToViewportPoint(origin);
            return viewportPoint.z > 0f &&
                   viewportPoint.x >= 0f && viewportPoint.x <= 1f &&
                   viewportPoint.y >= 0f && viewportPoint.y <= 1f;
        }

        public static int NotifyFlashTargets(Vector3 origin, float radius, float duration, GameObject ignoreRoot = null)
        {
            if (radius <= 0f)
                return 0;

            Collider[] colliders = Physics.OverlapSphere(origin, radius, ~0, QueryTriggerInteraction.Collide);
            var notified = new HashSet<IFlashbangTarget>();
            Transform ignoreTransform = ignoreRoot != null ? ignoreRoot.transform : null;

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null)
                    continue;

                if (ignoreTransform != null && col.transform.IsChildOf(ignoreTransform))
                    continue;

                IFlashbangTarget target = col.GetComponent<IFlashbangTarget>() ?? col.GetComponentInParent<IFlashbangTarget>();
                if (target != null && notified.Add(target))
                    target.OnFlashbangDetonated(origin, radius, duration);
            }

            return notified.Count;
        }
    }
}
