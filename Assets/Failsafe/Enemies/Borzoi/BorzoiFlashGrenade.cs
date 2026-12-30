using Failsafe.Scripts.EffectSystem;
using UnityEngine;

public sealed class BorzoiFlashGrenade : BaseGrеnadeObject
{
    [SerializeField, Min(0.1f)] private float _radius = 10f;
    [SerializeField, Min(0.1f)] private float _duration = 2.5f;

    private bool _detonated;

    public override float ExplosionRadius => _radius;

    public override void Explosion()
    {
        if (_detonated)
            return;

        _detonated = true;
        Vector3 origin = transform.position;
        FlashbangUtility.TryFlashPlayerCamera(origin, _radius, _duration);
        FlashbangUtility.NotifyFlashTargets(origin, _radius, _duration);

        Destroy(gameObject);
    }
}
