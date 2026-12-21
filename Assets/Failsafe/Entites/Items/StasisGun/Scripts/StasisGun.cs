using Failsafe.Scripts.EffectSystem;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Failsafe.Items
{
    [DisallowMultipleComponent, RequireComponent(typeof(Item))]
    public sealed class StasisGun : MonoBehaviour, IUsable
    {
        [SerializeField] private StasisGunData _config;
        [SerializeField] private Transform _muzzlePoint;

        private Camera _playerCam;
        private IEffectApplicationService _effects;
        private Item _item;
        private bool _isDefaultMode = true;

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
            _isDefaultMode = true;
            _playerCam = null;
            _effects = null;

            if (_item == null)
                return;

            if (_item.ItemData == null)
            {
                Debug.LogError("[StasisGun] ItemData is null.", _item);
                return;
            }

            if (_item.ItemData.Type != ItemType.StasisGun)
                Debug.LogWarning($"[StasisGun] Item type is {_item.ItemData.Type}, expected StasisGun.", _item);

            // ParseItem runs after the item is parented to the current holder.
            var scope = GetComponentInParent<LifetimeScope>(true);
            if (scope != null && scope.Container != null)
            {
                scope.Container.TryResolve(out _playerCam);
                scope.Container.TryResolve(out _effects);
            }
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
            // PlayerHandsSystem gates both the animation and the shot with this delay.
            useDelay = Mathf.Max(0.01f, _item.ItemData.UseDelay);
            startAltUseDelay = Mathf.Max(0f, _item.ItemData.StartAltUseDelay);
            altUseDelay = Mathf.Max(0f, _item.ItemData.UseAltDelay);
        }

        private void TryShoot()
        {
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
            if (_muzzlePoint == null)
            {
                Debug.LogError("[StasisGun] Assign Muzzle Point on the gun prefab.", this);
                return;
            }

            if (_config == null || !ProjectileSpawner.CanSpawn(_config.ProjectilePrefab, _config.ProjectileSpeed))
            {
                Debug.LogError("[StasisGun] Assign an active prefab with Projectile on its root and a positive speed in StasisGunData.", _config);
                return;
            }

            if (bundle == null)
            {
                Debug.LogError("[StasisGun] Assign the current mode's effects in ItemData.", data);
                return;
            }

            if (data.UsesEnergy && !_item.TryUseEnergy())
            {
                if (!data.EmptyUseSFX.IsNull)
                    SoundUtils3D.Play(_item.gameObject, data.EmptyUseSFX);

                global::Failsafe.Debugging.GameplayLog.Trace("[StasisGun] Empty energy.", _item);
                return;
            }

            if (!data.UseSFX.IsNull)
                SoundUtils3D.Play(_item.gameObject, data.UseSFX);

            // The camera selects the aim point. Only the projectile applies stasis.
            Transform cameraTransform = _playerCam.transform;
            Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
            float range = Mathf.Max(0.1f, data.UseRange);
            Vector3 target = Physics.Raycast(ray, out var hit, range, data.UseMask, QueryTriggerInteraction.Ignore)
                ? hit.point : ray.GetPoint(range);
            Vector3 origin = _muzzlePoint.position;
            Vector3 direction = target - origin;
            if (Vector3.Dot(direction, ray.direction) <= 0f)
                direction = ray.direction;

            ProjectileSpawner.Spawn(_config.ProjectilePrefab, origin, direction,
                _config.ProjectileSpeed, range, data.UseMask, _item.gameObject, bundle, _effects);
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
