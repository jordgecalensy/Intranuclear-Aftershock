using Failsafe.Scripts.EffectSystem;
using UnityEngine;
using VContainer.Unity;

namespace Failsafe.Items
{
    public class StasisGun : IUsable, ITickable
    {
        private readonly Camera _playerCam;
        private readonly IEffectApplicationService _effects;

        private Item _item;
        private GunStrategyHolder _gun;
        private bool _isDefaultMode = true;
        private float _fireRateTimer;

        public StasisGun(
            Camera playerCam,
            IEffectApplicationService effects)
        {
            _playerCam = playerCam;
            _effects = effects;
        }

        public void Tick()
        {
            if (_fireRateTimer > 0f)
                _fireRateTimer -= Time.deltaTime;
        }

        public ItemUseResult Use()
        {
            if (_item == null || _item.ItemData == null)
                return HoldClickResult();

            TryShoot();

            return HoldClickResult();
        }

        public ItemUseResult AltMode()
        {
            if (_item == null || _item.ItemData == null)
                return HoldClickResult();

            _isDefaultMode = !_isDefaultMode;

            if (!_item.ItemData.ModeSwitchSFX.IsNull)
                SoundUtils3D.Play(_item.gameObject, _item.ItemData.ModeSwitchSFX);

            Debug.Log($"[StasisGun] Default mode = {_isDefaultMode}", _item);
            return HoldClickResult();
        }

        public void ParseItem(Item item_object)
        {
            _item = item_object;
            _gun = _item != null ? _item.GetComponent<GunStrategyHolder>() : null;
            _isDefaultMode = true;
            _fireRateTimer = 0f;

            if (_item == null)
                return;

            if (_item.ItemData == null)
            {
                Debug.LogError("[StasisGun] ItemData is null.", _item);
                return;
            }

            if (_item.ItemData.Type != ItemType.StasisGun)
                Debug.LogWarning($"[StasisGun] Item type is {_item.ItemData.Type}, expected StasisGun.", _item);
        }

        public void GetItemUseDelays(out float startDelay, out float useDelay, out float startAltUseDelay, out float altUseDelay)
        {
            if (_item == null || _item.ItemData == null)
            {
                startDelay = 0f;
                useDelay = 0f;
                startAltUseDelay = 0f;
                altUseDelay = 0f;
                return;
            }

            startDelay = Mathf.Max(0f, _item.ItemData.StartUseDelay);
            useDelay = Mathf.Max(0f, _item.ItemData.UseDelay);
            startAltUseDelay = Mathf.Max(0f, _item.ItemData.StartAltUseDelay);
            altUseDelay = Mathf.Max(0f, _item.ItemData.UseAltDelay);
        }

        private void TryShoot()
        {
            if (_fireRateTimer > 0f)
                return;

            if (_playerCam == null)
            {
                Debug.LogError("[StasisGun] Player camera is null.");
                return;
            }

            if (_effects == null)
            {
                Debug.LogError("[StasisGun] IEffectApplicationService is null.");
                return;
            }

            ItemData data = _item.ItemData;
            EffectBundle bundle = _isDefaultMode ? data.DefaultModeEffects : data.AlternativeModeEffects;
            if (_gun == null || _gun.muzzlePoint == null ||
                !(_gun.strategy is ProjectileStrategy strategy) || strategy.stats == null ||
                strategy.stats.projectileSpeed <= 0f || strategy.projectilePrefab == null ||
                !strategy.projectilePrefab.TryGetComponent<Projectile>(out var prefab) || bundle == null)
            {
                Debug.LogError("[StasisGun] Check muzzle, projectile prefab, stats and mode effects.", _item);
                return;
            }

            if (data.UsesEnergy && !_item.TryUseEnergy())
            {
                if (!data.EmptyUseSFX.IsNull)
                    SoundUtils3D.Play(_item.gameObject, data.EmptyUseSFX);

                global::Failsafe.Debugging.GameplayLog.Trace("[StasisGun] Empty energy.", _item);
                return;
            }

            _fireRateTimer = Mathf.Max(0.01f, data.UseDelay);

            if (!data.UseSFX.IsNull)
                SoundUtils3D.Play(_item.gameObject, data.UseSFX);

            // The camera selects the aim point. Only the projectile applies stasis.
            Ray ray = _playerCam.ScreenPointToRay(Input.mousePosition);
            float range = Mathf.Max(0.1f, data.UseRange);
            Vector3 target = Physics.Raycast(ray, out var hit, range, data.UseMask)
                ? hit.point : ray.GetPoint(range);
            Vector3 origin = _gun.muzzlePoint.position;
            Vector3 direction = target - origin;
            if (Vector3.Dot(direction, ray.direction) <= 0f)
                direction = ray.direction;

            var projectile = Object.Instantiate(prefab, origin, Quaternion.LookRotation(direction));
            projectile.Initialize(strategy.stats.projectileSpeed, range, data.UseMask,
                1f, 0f, 0f, 0f, _item.gameObject, bundle, null, _effects);
        }

        private static ItemUseResult HoldClickResult()
        {
            return new ItemUseResult
            {
                ItemStateAfterUse = ItemState.Hold,
                UsageType = UsageType.ClickToUse
            };
        }
    }
}
