using Failsafe.Scripts.EffectSystem;
using UnityEngine;

[CreateAssetMenu(
    fileName = "StasisGunData",
    menuName = "ScriptableObjects/Entities/Items/StasisGunData")]
public class StasisGunData : ScriptableObject
{
    [Header("Projectile")]
    [Tooltip("Assign a prefab with Projectile on its root object.")]
    public Projectile ProjectilePrefab;
    [Min(0.01f), Tooltip("Flight speed in Unity units per second.")]
    public float ProjectileSpeed = 20f;

    // Kept for legacy scripts. The current gun reads these settings from ItemData and its effects.
    [HideInInspector] public float StasisDuration;
    [HideInInspector] public float FireRate;
    [HideInInspector] public int ChargeAmountMax;

    [HideInInspector] public EffectBundle DefaultModeEffects;
    [HideInInspector] public EffectBundle AlternativeModeEffects;

    [HideInInspector] public float StartUseDelay;
    [HideInInspector] public float UseDelay;

    [HideInInspector] public FMODUnity.EventReference GunshotSFX;
    [HideInInspector] public FMODUnity.EventReference EmptyShotSFX;
    [HideInInspector] public FMODUnity.EventReference ModeSwitchSFX;
}
