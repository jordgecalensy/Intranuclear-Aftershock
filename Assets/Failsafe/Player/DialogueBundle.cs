using UnityEngine;
using FMODUnity;

[CreateAssetMenu(fileName = "DialogueBundle", menuName = "ScriptableObjects/UI/DialogueBundle")]
public class DialogueBundle : ScriptableObject
{
    public Curators Curator;
    public CuratorEmotions Emotion;
    public EventReference VoiceLine;
}

public enum Curators
{
    Morgan_Mel,
}

public enum CuratorEmotions
{
    Angry,
    Concerned,
    Disgusted,
    Happy,
    Neutral,
    Sad,
    Smirking,
    Surprised,
}