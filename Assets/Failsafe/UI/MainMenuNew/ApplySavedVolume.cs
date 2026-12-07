using UnityEngine;
using Failsafe.Music;

public class ApplySavedVolume : MonoBehaviour
{
    private void Start() => GameAudioSettings.ApplyMasterVolume();
}
