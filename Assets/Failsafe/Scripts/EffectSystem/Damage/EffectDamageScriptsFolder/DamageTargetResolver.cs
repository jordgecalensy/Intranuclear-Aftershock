using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.Health;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Scripts.Damage
{
    public readonly struct DamageTarget
    {
        private readonly IDamageable _damageable;
        private readonly IHealth _health;
        private readonly WeakPoint _weakPoint;

        public readonly GameObject GameObject;

        public bool IsValid => _damageable != null || _health != null;

        // Один получатель может иметь несколько коллайдеров и Rigidbody.
        public object Identity => (object)_health ?? _damageable;

        public DamageTarget(
            IDamageable damageable,
            IHealth health,
            GameObject gameObject,
            WeakPoint weakPoint = null)
        {
            _damageable = damageable;
            _health = health;
            GameObject = gameObject;
            _weakPoint = weakPoint;
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (!IsValid)
                return;

            if (_health != null)
            {
                if (_health.IsDead)
                    return;

                if (damage.Amount <= 0f)
                    return;

                WeakPoint weakPoint = _weakPoint != null && _weakPoint.isActiveAndEnabled
                    ? _weakPoint
                    : null;
                float amount = damage.Amount * (weakPoint != null ? weakPoint.DamageMultiplier : 1f);
                if (amount <= 0f) return;

                float healthBefore = _health.CurrentHealth;
                _health.AddHealth(-amount);
                // Сопротивления уже применены; учитываем реальное изменение HP, включая смертельный удар.
                if (weakPoint != null)
                    weakPoint.RegisterDamage(Mathf.Max(0f, healthBefore - _health.CurrentHealth));
                return;
            }

            _damageable?.TakeDamage(damage);
        }
    }

    public static class DamageTargetResolver
    {
        public static bool TryResolve(EffectContext context, out DamageTarget target)
        {
            return TryResolve(context.HitCollider, context.RestrictDamageToContact, out target);
        }

        public static bool TryResolve(Collider collider, out DamageTarget target)
        {
            return TryResolve(collider, false, out target);
        }

        private static bool TryResolve(Collider collider, bool restrictToContact, out DamageTarget target)
        {
            target = default;
            if (collider == null)
                return false;

            // A level root can contain unrelated targets and thousands of static colliders.
            LifetimeScope scope = FindClosestScope(collider, restrictToContact);
            return TryResolveHealthFromScope(collider, scope, out target) ||
                   TryResolveDamageable(collider, restrictToContact, out target);
        }

        private static bool TryResolveHealthFromScope(Collider collider, LifetimeScope scope, out DamageTarget target)
        {
            target = default;

            if (scope == null || scope.Container == null)
                return false;

            try
            {
                IHealth health = scope.Container.Resolve<IHealth>();

                if (health == null)
                    return false;

                target = new DamageTarget(
                    null,
                    health,
                    GetTargetObject(collider),
                    collider.GetComponentInParent<WeakPoint>());

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryResolveDamageable(Collider collider, bool restrictToContact, out DamageTarget target)
        {
            target = default;

            IDamageable damageable = collider.GetComponentInParent<IDamageable>();

            if (damageable == null && collider.attachedRigidbody != null)
                damageable = collider.attachedRigidbody.GetComponentInChildren<IDamageable>();

            if (damageable == null && !restrictToContact)
                damageable = collider.transform.root.GetComponentInChildren<IDamageable>();

            if (damageable == null)
                return false;

            target = new DamageTarget(
                damageable,
                null,
                GetTargetObject(collider));

            return true;
        }

        private static LifetimeScope FindClosestScope(Collider collider, bool restrictToContact)
        {
            LifetimeScope scope = collider.GetComponentInParent<LifetimeScope>();

            if (scope != null)
                return scope;

            Rigidbody body = collider.attachedRigidbody;
            if (body != null)
            {
                scope = body.GetComponentInParent<LifetimeScope>();
                if (scope != null)
                    return scope;
            }

            if (restrictToContact)
                return body != null ? body.GetComponentInChildren<LifetimeScope>() : null;

            return collider.transform.root.GetComponentInChildren<LifetimeScope>();
        }

        private static GameObject GetTargetObject(Collider collider)
        {
            if (collider.attachedRigidbody != null)
                return collider.attachedRigidbody.gameObject;

            return collider.gameObject;
        }
    }
}
