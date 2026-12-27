using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis
{
    /// <summary>
    /// Pure ScriptableObject configuration for Nemesis (CSM-9X).
    /// Contains zero mutable runtime state — all timers and escalation counters live in NemesisDirector / NemesisAgent.
    /// </summary>
    [CreateAssetMenu(fileName = "NemesisConfig", menuName = "ScriptableObjects/Nemesis Config", order = 3)]
    public sealed class NemesisConfig : ScriptableObject
    {
        [Header("Director & Spawn Rules")]
        [Tooltip("Немезида не появляется в первые N секунд забега (по ТЗ ~5 минут = 300с).")]
        [Min(0f)] public float InitialLockoutSeconds = 300f;

        [Tooltip("Минимальная пауза между визитами в режиме слежки.")]
        [Min(0f)] public float ReconVisitCooldownSeconds = 45f;

        [Tooltip("Сколько вспышек нужно стриггерить игроку, чтобы Немезида перешла в режим охоты.")]
        [Min(1)] public int ProvocationsBeforeHunt = 3;

        [Tooltip("Если включено: на финальной (N-й) провокации вместо вспышки-побега Немезида сразу трансформируется на месте. По умолчанию выключено: на 3/3 тоже даёт вспышку и пропадает, а в Hunt появляется со следующего визита спереди.")]
        public bool TransformImmediatelyOnFinalProvocation = false;

        [Tooltip("Через сколько секунд Немезида возвращается в режиме охоты (независимо от триггер-зон).")]
        [Min(1f)] public float HuntReturnIntervalMin = 25f;
        [Min(1f)] public float HuntReturnIntervalMax = 45f;

        [Header("Spawn Placement (NavMesh)")]
        [Min(2f)] public float ReconSpawnMinDistance = 11f;
        [Min(3f)] public float ReconSpawnMaxDistance = 18f;
        [Min(2f)] public float AmbushSpawnMinDistance = 5f;
        [Min(3f)] public float AmbushSpawnMaxDistance = 8.5f;
        [Tooltip("Слои препятствий для проверки линии видимости и спавна (Default | Walls | Ledge | floor).")]
        public LayerMask ObstructionMask = (1 << 0) | (1 << 8) | (1 << 9) | (1 << 12);

        [Header("Stalking Phase (Always-Cloaked Cover-Peek Recon)")]
        [Min(5f)] public float StalkDurationMin = 30f;
        [Min(5f)] public float StalkDurationMax = 50f;
        [Tooltip("Комфортная дистанция слежки и поиска углов вокруг игрока.")]
        [Min(2f)] public float PreferredStalkDistance = 14f;
        [Tooltip("Базовая скорость скрытной походки вблизи (совпадает с клипом Walk_Stalk = 0.74 м/с).")]
        [Min(0.1f)] public float StalkCloseSpeed = 0.74f;
        [Tooltip("Скорость скрытного сокращения дистанции и смены укрытия, когда Немезида вне поля зрения.")]
        [Min(0.5f)] public float OffscreenCatchUpSpeed = 4.5f;
        [Tooltip("Уровень оптического камуфляжа во время слежки/выглядывания (0.84 = полупрозрачный силуэт Хищника).")]
        [Range(0.5f, 0.94f)] public float StalkCloakAmount = 0.84f;
        [Tooltip("Уровень камуфляжа при скрытной перебежке за кадром (0.97 = полностью невидим).")]
        [Range(0.85f, 1f)] public float OffscreenRelocateCloakAmount = 0.97f;
        [Min(6f)] public float CoverSearchRadius = 26f;
        [Tooltip("Минимальная горизонтальная дистанция, ближе которой Немезида не выбирает укрытия и отступает дальше.")]
        [Min(2f)] public float CoverMinPlayerDistance = 10.5f;
        [Min(10f)] public float CoverMaxPlayerDistance = 24f;
        [Min(2f)] public float CoverRelocateInterval = 8.5f;
        [Min(1f)] public float HeadEyeHeight = 2.02f;

        [Header("Optional Anti-Ignore Intel Beacon")]
        [Tooltip("Если включено: при долгом игнорировании Немезида тихо передаёт координаты игрока ближайшим свободным роботам (без поднятия тревоги, пока они сами не увидят игрока).")]
        public bool EnableIntelBeacon = false;
        [Min(1f)] public float IntelScanDelaySeconds = 12f;
        [Min(1f)] public float IntelPingIntervalSeconds = 6f;
        [Tooltip("Максимальная дистанция поиска свободных роботов для передачи координат (м).")]
        [Min(5f)] public float IntelMaxRange = 45f;
        [Tooltip("Сколько ближайших свободных роботов получают координаты игрока за один пинг.")]
        [Min(1)] public int IntelMaxRecipients = 1;
        [Tooltip("Проверять достижимость координат по NavMesh перед отправкой робота.")]
        public bool IntelRequireNavMeshPath = true;

        [Header("Player Gaze, Evade Stealth & Fast Flash Escape")]
        [Tooltip("Максимальная дистанция, на которой взгляд игрока считается направленным на Немезиду.")]
        [Min(2f)] public float GazeDetectionMaxDistance = 30f;
        [Tooltip("Узкая половина угла центра экрана, при которой игрок ПРЯМ смотрит на Немезиду (градусы).")]
        [Range(3f, 25f)] public float GazeFocusHalfAngle = 9f;
        [Tooltip("Половина угла зоны внимания вокруг прицела (уже стандартного FOV, чтобы случайное мелькание с краю не пугало Немезиду).")]
        [Range(5f, 35f)] public float GazeNoticeHalfAngle = 14f;
        [Tooltip("Сколько секунд игрок должен реально смотреть на Немезиду, прежде чем она решит что её заметили (случайный проход камерой игнорируется).")]
        [Min(0f)] public float GazeNoticeConfirmSeconds = 0.55f;
        [Tooltip("Длительность тихого ухода в стелс, если игрок заметил силуэт и отвернулся.")]
        [Min(2f)] public float EvadeStealthDuration = 4.5f;
        [Tooltip("Сколько секунд прицельного взгляда прямо на Немезиду нужно для срыва невидимости и вспышки.")]
        [Min(0.2f)] public float GazeSecondsBeforeFlashCharge = 1.6f;
        [Tooltip("Скорость спада шкалы взгляда, когда игрок отвернулся (сек/сек).")]
        [Min(0f)] public float GazeDecayRate = 1.1f;
        [Tooltip("Если включено: при отведении взгляда во время Flash_Charge зарядка прерывается. По умолчанию выключено: начатая вспышка всегда доводится до конца.")]
        public bool AbortFlashChargeOnLookAway = false;
        [Tooltip("Дистанция в упор (м): если игрок подошёл так близко в прямой видимости на том же этаже, Немезида мгновенно срывает стелс и даёт вспышку (или сразу трансформируется в охоту на 3-й провокации).")]
        [Min(1f)] public float CloseProximityFlashDistance = 4.2f;

        [Header("Chest Flash Emitter (Fast Uncloak + Burst)")]
        [Tooltip("Ускорение анимации зарядки вспышки (2.1x ≈ 1.15с вместо 2.4с).")]
        [Range(0.8f, 3.5f)] public float FlashChargeAnimSpeed = 2.1f;
        [Tooltip("Ускорение анимации выстрела вспышки (1.4x ≈ 1.15с, детонация через ~0.17с).")]
        [Range(0.8f, 3f)] public float FlashFireAnimSpeed = 1.4f;
        [Min(2f)] public float FlashBlindRadius = 22f;
        [Min(0.2f)] public float FlashBlindDuration = 2.8f;
        public bool FlashRequireLineOfSight = true;

        [Header("Hunt / Ambush / Combat Phase")]
        [Min(5f)] public float HuntChaseDuration = 30f;
        [Tooltip("Скорость преследования в бою (выше шага игрока 3.5 м/с, ниже спринта 6.5 м/с).")]
        [Min(1f)] public float HuntChaseSpeed = 5.2f;
        [Tooltip("Множитель скорости анимации Transform_ToCombat при резкой засаде (1.25x ≈ 1.76с).")]
        [Range(0.8f, 2f)] public float AmbushTransformSpeed = 1.25f;
        [Tooltip("Время снятия камуфляжа параллельно с трансформацией при засаде.")]
        [Min(0.05f)] public float AmbushUncloakDuration = 0.45f;

        [Header("Melee Attacks (Impale & SlashCombo)")]
        [Min(0.5f)] public float ImpaleRange = 3.15f;
        [Tooltip("Реальная дальность поражения выпада Impale (м) с учётом длины клинков и радиуса игрока.")]
        [Min(0.5f)] public float ImpaleHitReach = 2.90f;
        [Min(1f)] public float ImpaleDamage = 65f;
        [Min(0.5f)] public float SlashComboRange = 2.25f;
        [Tooltip("Реальная дальность поражения Х-атаки SlashCombo (м) по передней дуге.")]
        [Min(0.5f)] public float SlashHitReach = 2.35f;
        [Min(1f)] public float SlashComboHitDamage = 35f;
        [Min(0.1f)] public float AttackCooldown = 1.0f;
        [Tooltip("Множитель скорости преследования ВО ВРЕМЯ удара (0.92 * 5.2 ≈ 4.8 м/с — быстрее шага игрока 3.5 м/с, нельзя просто отойти).")]
        [Range(0.2f, 1.2f)] public float AttackMoveSpeedMultiplier = 0.92f;
        [Tooltip("Базовая дистанция остановки при Х-атаке (м), при Impale автоматически +0.25 м, чтобы Немезида не клипалась в камеру.")]
        [Min(0.8f)] public float AttackStopDistance = 1.55f;
        [Tooltip("Скорость проигрывания анимаций ударов на слое UpperBody.")]
        [Range(0.7f, 2f)] public float AttackAnimSpeed = 1.10f;
        public EffectBundle ImpaleHitEffects;
        public EffectBundle SlashHitEffects;

        [Header("Counterplay (EMP & Flashbang Burnout)")]
        [Tooltip("На сколько секунд EMP-граната отключает маскировку и сбивает зарядку вспышки.")]
        [Min(0.5f)] public float EmpCloakDisableDuration = 5f;
        [Tooltip("Задержка после завершения коллапса Stun_FlashBurnout перед окончательным исчезновением.")]
        [Min(0f)] public float BurnoutDespawnDelay = 0.6f;

        [Header("Animation Reference Speeds (In-Place Calibration)")]
        [Min(0.1f)] public float WalkStalkBaseSpeed = 0.74f;
        [Min(0.1f)] public float RunChaseBaseSpeed = 3.16f;
    }
}
