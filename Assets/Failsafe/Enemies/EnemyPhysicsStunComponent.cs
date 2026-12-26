using UnityEngine;

/// <summary>
/// Компонент, обрабатывающий физические столкновения.
/// Вызывает состояние StunnedState при сильном ударе или поворачивает врага при слабом.
/// </summary>
public class EnemyPhysicsStunComponent : MonoBehaviour
{
    private Enemy_ScriptableObject _physicsStunData;
    private Enemy _enemy;
    private bool _hasExplicitSettings;
    private int _minStunTime;
    private int _maxStunTime;
    private float _stunMultiplier;

    public void Configure(int minStunTime, int maxStunTime, float stunMultiplier)
    {
        _minStunTime = minStunTime;
        _maxStunTime = maxStunTime;
        _stunMultiplier = stunMultiplier;
        _hasExplicitSettings = true;
    }

    void Start()
    {
        _enemy = GetComponent<Enemy>();
        // EnemyNavMeshActions здесь больше не нужен, так как мы не используем навигацию для реакции на физику
        if (_enemy != null && !_hasExplicitSettings)
        {
            _physicsStunData = _enemy.EnemyConfig;
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        // Проверка на корректность данных столкновения
        if (_enemy == null || collision.rigidbody == null) return;
        if (!_hasExplicitSettings && _physicsStunData == null) return;

        int minStunTime = _hasExplicitSettings ? _minStunTime : _physicsStunData.MinStunTime;
        int maxStunTime = _hasExplicitSettings ? _maxStunTime : _physicsStunData.MaxStunTime;
        float stunMultiplier = _hasExplicitSettings ? _stunMultiplier : _physicsStunData.StunMultiplier;

        // Расчет "силы" стана на основе кинетической энергии
        var stunTime = Mathf.Pow(collision.relativeVelocity.magnitude, 2) * collision.rigidbody.mass * stunMultiplier;
        
        // Вектор направления удара (откуда прилетело)
        // -5f — инвертируем импульс, чтобы враг повернулся лицом к опасности
        Vector3 impactDirection = collision.impulse.normalized * -5f; 

        if (stunTime > minStunTime)
        {
            // Ограничиваем максимальное время стана
            stunTime = Mathf.Min(stunTime, (float)maxStunTime);
            
            // Передаем направление и время в Enemy (который переведет StateMachine)
            _enemy.StunnedState(impactDirection, stunTime / 1000f);
            
            global::Failsafe.Debugging.GameplayLog.Trace($"Physics Stun applied: {stunTime / 1000f}s");
        }
        else
        {
            // Слабый удар: просто поворачиваемся к источнику угрозы
            RotateToImpact(impactDirection);
        }
    }

    /// <summary>
    /// Локальный метод поворота к источнику удара.
    /// Используется мгновенный поворот, так как это реакция на физический импульс.
    /// </summary>
    private void RotateToImpact(Vector3 direction)
    {
        direction.y = 0; // Игнорируем наклон по вертикали
        
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion lookRotation = Quaternion.LookRotation(direction);
            transform.rotation = lookRotation;
        }
    }
}