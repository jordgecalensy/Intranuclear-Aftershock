using System;
using FMODUnity;
using UnityEngine;

namespace Failsafe.Music
{
    public static class GameAudioSettings
    {
        private const string MasterKey = "FMOD_MasterVolume";
        private const string MusicKey = "FMOD_MusicVolume";

        public static float MasterVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, 1f));
        public static float MusicVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
        public static event Action MusicVolumeChanged;

        public static void ApplyMasterVolume()
        {
            float volume = MasterVolume;
            AudioListener.volume = volume;
            if (RuntimeManager.StudioSystem.getBus("bus:/", out var masterBus) == FMOD.RESULT.OK)
                masterBus.setVolume(volume);
        }

        public static void SetMasterVolume(float volume)
        {
            PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(volume));
            ApplyMasterVolume();
        }

        public static void SetMusicVolume(float volume)
        {
            PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(volume));
            MusicVolumeChanged?.Invoke();
        }
    }
}
