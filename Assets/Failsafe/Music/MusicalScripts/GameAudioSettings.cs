using System;
using FMODUnity;
using UnityEngine;

namespace Failsafe.Music
{
    public static class GameAudioSettings
    {
        public const float DefaultVolume = 1f;
        private const string MasterKey = "FMOD_MasterVolume";
        private const string MusicKey = "FMOD_MusicVolume";

        private static float? _masterPreview;
        private static float? _musicPreview;

        public static float MasterVolume => _masterPreview ?? Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, DefaultVolume));
        public static float MusicVolume => _musicPreview ?? Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, DefaultVolume));
        public static event Action MusicVolumeChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearPreview()
        {
            _masterPreview = null;
            _musicPreview = null;
        }

        public static void ApplyMasterVolume()
        {
            float volume = MasterVolume;
            AudioListener.volume = volume;
            if (RuntimeManager.StudioSystem.getBus("bus:/", out var masterBus) == FMOD.RESULT.OK)
                masterBus.setVolume(volume);
        }

        public static void PreviewMasterVolume(float volume)
        {
            _masterPreview = Mathf.Clamp01(volume);
            ApplyMasterVolume();
        }

        public static void PreviewMusicVolume(float volume)
        {
            _musicPreview = Mathf.Clamp01(volume);
            MusicVolumeChanged?.Invoke();
        }

        public static void SaveVolume()
        {
            PlayerPrefs.SetFloat(MasterKey, MasterVolume);
            PlayerPrefs.SetFloat(MusicKey, MusicVolume);
            PlayerPrefs.Save();
            ClearPreview();
        }

        public static void DiscardVolumePreview()
        {
            bool masterChanged = _masterPreview.HasValue;
            bool musicChanged = _musicPreview.HasValue;
            ClearPreview();
            if (masterChanged)
                ApplyMasterVolume();
            if (musicChanged)
                MusicVolumeChanged?.Invoke();
        }
    }
}
