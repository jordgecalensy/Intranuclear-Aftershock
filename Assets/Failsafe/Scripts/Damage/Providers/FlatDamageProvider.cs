using Failsafe.Scripts.Damage.Implementation;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Scripts.Damage.Providers
{
    public class FlatDamageProvider : IDamageProvider<FlatDamage>
    {
        private readonly IHealth health;
        private readonly CharacterController _player;

        public FlatDamageProvider(IHealth health, CharacterController player)
        {
            this.health = health;
            _player = player;
        }
        
        public void Provide(FlatDamage damage)
        {
            if (health.IsDead)
                return;
            DamageResistanceComponent resistance = _player != null
                ? DamageResistanceUtility.ResolveResistanceComponent(_player.gameObject) : null;
            float multiplier = resistance != null ? resistance.GetDamageMultiplier(DamageType.Physical) : 1f;
            health.AddHealth(-Mathf.Max(0f, damage.DamageAmount) * multiplier);
        }
    }
}
