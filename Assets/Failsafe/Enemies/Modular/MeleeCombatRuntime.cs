using System;
using System.Collections.Generic;
using Failsafe.Scripts.EffectSystem;

namespace Failsafe.Enemies.Modular
{
    /// <summary>
    /// Narrow runtime service owned by MeleeAttackModuleConfig.
    /// Decouples MeleeAttackState from concrete enemies (e.g. Borzoi grenade depletion or retreat counterattack)
    /// without introducing a global god-object blackboard.
    /// </summary>
    public sealed class MeleeCombatRuntime
    {
        private readonly List<Func<float>> _damageMultipliers = new List<Func<float>>();
        private readonly List<Func<float>> _cooldownMultipliers = new List<Func<float>>();
        private readonly List<Func<EffectBundle>> _extraEffectsProviders = new List<Func<EffectBundle>>();
        private readonly List<Func<bool>> _fastWindupPredicates = new List<Func<bool>>();

        public float BaseDamage { get; }

        public event Action SwingCompleted;

        public MeleeCombatRuntime(float baseDamage)
        {
            BaseDamage = baseDamage;
        }

        public void AddDamageMultiplier(Func<float> provider)
        {
            if (provider != null) _damageMultipliers.Add(provider);
        }

        public void AddCooldownMultiplier(Func<float> provider)
        {
            if (provider != null) _cooldownMultipliers.Add(provider);
        }

        public void AddExtraEffectsProvider(Func<EffectBundle> provider)
        {
            if (provider != null) _extraEffectsProviders.Add(provider);
        }

        public void AddFastWindupPredicate(Func<bool> predicate)
        {
            if (predicate != null) _fastWindupPredicates.Add(predicate);
        }

        public float GetEffectiveDamageMultiplier()
        {
            float result = 1f;
            for (int i = 0; i < _damageMultipliers.Count; i++)
                result *= _damageMultipliers[i]();
            return result;
        }

        public float GetEffectiveDamage() => BaseDamage * GetEffectiveDamageMultiplier();

        public float GetEffectiveCooldownMultiplier()
        {
            float result = 1f;
            for (int i = 0; i < _cooldownMultipliers.Count; i++)
                result *= _cooldownMultipliers[i]();
            return result;
        }

        public EffectBundle GetExtraSwingEffects()
        {
            for (int i = 0; i < _extraEffectsProviders.Count; i++)
            {
                EffectBundle bundle = _extraEffectsProviders[i]();
                if (bundle != null)
                    return bundle;
            }

            return null;
        }

        public bool ShouldUseFastWindup()
        {
            for (int i = 0; i < _fastWindupPredicates.Count; i++)
            {
                if (_fastWindupPredicates[i]())
                    return true;
            }

            return false;
        }

        public void NotifySwingCompleted() => SwingCompleted?.Invoke();
    }
}
