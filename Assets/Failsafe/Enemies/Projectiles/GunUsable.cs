using Failsafe.Items;
using UnityEngine;

public class GunUsable : IUsable
{
    private readonly WeaponController _weaponController;
    private readonly ShootAction _shootAction;
    
    // Кэшируем задержки
    private float _startDelay;
    private float _useDelay;
    private float _altStartDelay;
    private float _altUseDelay;

    public GunUsable(WeaponController weaponController, Camera camera)
    {
        _weaponController = weaponController;
        _shootAction = new ShootAction(weaponController, camera.transform);
    }

    public void ParseItem(Item item)
    {
        // 1. Получаем данные с префаба
        var holder = item.GetComponent<GunStrategyHolder>();
        
        if (holder != null && holder.strategy != null)
        {
            // 2. Передаем стратегию в контроллер
            _weaponController.weaponStrategy = holder.strategy;

            // 3. --- ВАЖНО: Назначаем точку выстрела ---
            // Если у модели есть точка дула - берем её. 
            // Если забыли назначить - стреляем от центра предмета.
            if (holder.muzzlePoint != null)
            {
                _weaponController.firePoint = holder.muzzlePoint;
            }
            else
            {
                Debug.LogWarning($"У оружия {item.name} не назначен MuzzlePoint! Стреляем из центра объекта.");
                _weaponController.firePoint = item.transform;
            }

            // 4. Инициализируем (сбрасываем патроны, если нужно, или загружаем сохраненные)
            _weaponController.InitializeWeapon();

            // 5. Настраиваем задержки для системы рук
            _startDelay = 0f;
            _useDelay = holder.strategy.stats.fireRate; // Задержка между выстрелами
        }
        else
        {
            Debug.LogError($"ОШИБКА: На предмете {item.name} нет компонента GunStrategyHolder или не назначена стратегия!");
        }
    }

    // Этот метод определяет тип использования (зажать или кликнуть)
    public ItemUseResult Use()
    {
        return _shootAction.Shoot();
    }

    public void Reload()
    {
        _weaponController.StartReload();
    }

    public ItemUseResult AltMode()
    {
        // Логика прицеливания (ADS) будет здесь
        return new ItemUseResult() { ItemStateAfterUse = ItemState.Hold, UsageType = UsageType.ClickToUse };
    }

    public void GetItemUseDelays(out float start, out float delay, out float altStart, out float altDelay)
    {
        start = _startDelay;
        delay = _useDelay;
        altStart = _altStartDelay;
        altDelay = _altUseDelay;
    }
}
