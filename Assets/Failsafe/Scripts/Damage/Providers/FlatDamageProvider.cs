using Failsafe.Scripts.Damage.Implementation;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Scripts.Damage.Providers
{
    public class FlatDamageProvider : IDamageProvider<FlatDamage>
    {
        private readonly IHealth health;
        private readonly GameObject _target;

        public FlatDamageProvider(IHealth health, GameObject target)
        {
            this.health = health;
            _target = target;
        }
        
        public void Provide(FlatDamage damage)
        {
            if (health.IsDead)
                return;
            DamageResistanceComponent resistance = DamageResistanceUtility.ResolveResistanceComponent(_target);
            float multiplier = resistance != null ? resistance.GetDamageMultiplier(DamageType.Physical) : 1f;
            health.AddHealth(-Mathf.Max(0f, damage.DamageAmount) * multiplier);
        }
    }
}
