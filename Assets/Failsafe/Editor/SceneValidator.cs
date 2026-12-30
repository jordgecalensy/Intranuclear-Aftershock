using System;
using System.Collections.Generic;
using Failsafe.Enemies;
using Failsafe.GameSceneServices;
using Failsafe.Scripts.Damage.Implementation;
using Failsafe.Scripts.Destruction;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.SaveSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Failsafe.Editor
{
    internal sealed class SceneIssue
    {
        public readonly GameObject Target;
        public readonly GameObject Related;
        public readonly string Group;
        public readonly string Path;
        public readonly string Message;
        public readonly bool Warning;
        public readonly bool Inactive;

        public SceneIssue(GameObject target, string group, string message, bool warning, GameObject related)
        {
            Target = target;
            Related = related;
            Group = group;
            Message = message;
            Warning = warning;
            Inactive = !target.activeInHierarchy;
            var names = new Stack<string>();
            for (Transform current = target.transform; current != null; current = current.parent)
                names.Push(current.name);

            Path = target.scene.name + " / " + string.Join(" / ", names);
        }
    }

    // One instance per scan. No listeners, persistent state or edits to scene objects.
    internal sealed class SceneValidator
    {
        private readonly List<SceneIssue> _issues = new();
        private readonly List<GameSceneLifetimeScope> _scopes = new();
        private readonly Dictionary<string, List<GameObject>> _ids = new(StringComparer.Ordinal);
        private readonly List<FireAreaAdvanced> _fires = new();
        private readonly HashSet<Collider> _unsupported = new();

        public static List<SceneIssue> Scan(IEnumerable<Scene> scenes)
        {
            var validator = new SceneValidator();
            var transforms = new List<Transform>();
            var components = new List<Component>();
            foreach (Scene scene in scenes)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    root.GetComponentsInChildren(true, transforms);
                    foreach (Transform item in transforms)
                    {
                        item.GetComponents(components);
                        validator.CheckObject(item.gameObject, components);
                    }
                }
            }

            validator.CheckRegistrations();
            validator.CheckFireContacts();
            return validator._issues;
        }

        private void Report(GameObject target, string group, string message, bool warning = false, GameObject related = null)
        {
            _issues.Add(new SceneIssue(target, group, message, warning, related));
        }

        private void CheckObject(GameObject owner, List<Component> components)
        {
            int missing = 0;
            int providers = 0;
            foreach (Component component in components)
            {
                if (component == null)
                {
                    missing++;
                    continue;
                }

                if (component is IRunPersistentStateProvider)
                    providers++;

                switch (component)
                {
                    case GameSceneLifetimeScope scope when scope.autoRun && owner.activeInHierarchy:
                        _scopes.Add(scope);
                        break;
                    case ElevatorController elevator:
                        CheckElevator(elevator);
                        break;
                    case Collider collider:
                        CheckCollider(collider);
                        break;
                    case FireAreaAdvanced fire when fire.isActiveAndEnabled && fire.maxTargetsPerTick > 0:
                        _fires.Add(fire);
                        break;
                    case RunPersistentObject persistent:
                        CheckPersistent(persistent);
                        break;
                    case PlacedEnemySaveIdentity identity:
                        CheckIdentity(owner, identity.InstanceId, "placed:");
                        if (!owner.TryGetComponent<Enemy>(out _))
                            Report(owner, "Враги", "На объекте PlacedEnemySaveIdentity отсутствует Enemy.");
                        break;
                    case Enemy enemy:
                        CheckEnemy(enemy);
                        break;
                    case EnemyLifetimeScope enemyScope when !owner.TryGetComponent<Enemy>(out _):
                        Report(enemyScope.gameObject, "Враги", "EnemyLifetimeScope требует Enemy на том же объекте.");
                        break;
                    case BreakableObject breakable:
                        CheckBreakable(breakable);
                        break;
                }
            }

            if (missing > 0)
                Report(owner, "Отсутствующие скрипты", $"Missing Script × {missing}. Восстановите ссылки на скрипты.");
            if (providers > 1 && owner.TryGetComponent<RunPersistentObject>(out _))
                Report(owner, "Сохранения", "На одном объекте допускается только один IRunPersistentStateProvider.");
        }

        private void CheckRegistrations()
        {
            if (_scopes.Count > 1)
            {
                foreach (GameSceneLifetimeScope scope in _scopes)
                    Report(scope.gameObject, "Дубли GameSceneLifetimeScope",
                        $"Активных контейнеров с Auto Run — {_scopes.Count}. Оставьте один источник регистрации world и enemies.");
            }

            foreach (var pair in _ids)
            {
                if (pair.Value.Count < 2)
                    continue;

                foreach (GameObject owner in pair.Value)
                    Report(owner, "Повторяющиеся ID", $"ID «{pair.Key}» используется на {pair.Value.Count} объектах.");
            }
        }

        private void CheckIdentity(GameObject owner, string value, string prefix)
        {
            string id = value?.Trim();
            if (string.IsNullOrEmpty(id) || !id.StartsWith(prefix, StringComparison.Ordinal) || id.Length == prefix.Length)
            {
                Report(owner, "Сохранения", $"Нет корректного ID. Ожидается префикс «{prefix}» и уникальное значение.");
                return;
            }

            if (!_ids.TryGetValue(id, out var objects))
                _ids.Add(id, objects = new List<GameObject>());
            objects.Add(owner);
        }

        private void CheckPersistent(RunPersistentObject item)
        {
            string prefix = (item.PersistentId ?? "").Trim().StartsWith("spawned-object:", StringComparison.Ordinal)
                ? "spawned-object:" : "placed-object:";
            CheckIdentity(item.gameObject, item.PersistentId, prefix);
            using var data = new SerializedObject(item);
            if (data.FindProperty("_captureRigidbody").boolValue && !item.TryGetComponent<Rigidbody>(out _))
                Report(item.gameObject, "Сохранения", "Включён Capture Rigidbody, но на объекте нет Rigidbody.");
        }

        private void CheckEnemy(Enemy enemy)
        {
            GameObject owner = enemy.gameObject;
            bool placed = owner.TryGetComponent<PlacedEnemySaveIdentity>(out _);
            if (!placed)
                Report(owner, "Враги", "Нет PlacedEnemySaveIdentity. Враг не попадёт в сохранение расставленных врагов.", true);

            if (enemy.ArchetypeConfig == null)
                Report(owner, "Враги", "Назначьте Enemy Archetype Config.");
            else if (placed && string.IsNullOrWhiteSpace(enemy.ArchetypeConfig.PersistenceArchetypeId))
                Report(owner, "Враги", "В Enemy Archetype Config пустой Persistence Archetype ID.");

            if (!owner.TryGetComponent<EnemyLifetimeScope>(out var scope))
            {
                Report(owner, "Враги", "Нет локального EnemyLifetimeScope. Проверьте источник IHealth.", true);
                return;
            }

            if (!owner.TryGetComponent<DamageableComponent>(out _))
                Report(owner, "Враги", "Для EnemyLifetimeScope нужен DamageableComponent на том же объекте.");
            if (!placed)
                return;

            if (!owner.activeInHierarchy || !scope.autoRun)
                Report(owner, "Инициализация врагов", "Регистрация охватывает и неактивных врагов. IHealth может не успеть инициализироваться.", true);

            using var data = new SerializedObject(scope);
            var targets = data.FindProperty("autoInjectGameObjects");
            for (int i = 0; targets != null && i < targets.arraySize; i++)
            {
                if (targets.GetArrayElementAtIndex(i).objectReferenceValue is GameObject target &&
                    enemy.transform.IsChildOf(target.transform))
                    return;
            }

            Report(owner, "Инициализация врагов", "Auto Inject Game Objects не охватывает Enemy. Проверьте привязку IHealth.", true);
        }

        private void CheckElevator(ElevatorController elevator)
        {
            using var data = new SerializedObject(elevator);
            int floor = data.FindProperty("_startFloor").intValue;
            var points = data.FindProperty("_points");
            string problem = null;
            if (points.arraySize == 0)
                problem = "Список Points пуст. Добавьте точки и задайте Start Floor начиная с 1.";
            else if (floor < 1 || floor > points.arraySize)
                problem = $"Start Floor = {floor}. Допустимый диапазон от 1 до {points.arraySize}.";

            for (int i = 0; i < points.arraySize; i++)
            {
                if (points.GetArrayElementAtIndex(i).objectReferenceValue == null)
                    problem += $" Не назначена точка {i + 1}.";
            }

            if (problem != null)
                Report(elevator.gameObject, "Лифты и движущиеся платформы", problem.Trim());
        }

        private void CheckCollider(Collider collider)
        {
            if (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider)
                return;

            if (collider is MeshCollider mesh)
            {
                if (mesh.sharedMesh == null)
                {
                    Report(mesh.gameObject, "MeshCollider", "Не назначен Mesh. Проверьте, создаётся ли он программно.", true);
                    return;
                }
                if (mesh.convex)
                    return;

                Rigidbody body = mesh.attachedRigidbody ?? mesh.GetComponentInParent<Rigidbody>(true);
                if (body != null && !body.isKinematic)
                    Report(mesh.gameObject, "Невыпуклый MeshCollider на динамическом теле",
                        $"Rigidbody «{body.name}». Проверьте форму коллизии и необходимость динамики.", related: body.gameObject);
                if (mesh.isTrigger)
                    Report(mesh.gameObject, "Невыпуклый MeshCollider в режиме Trigger",
                        "Для триггера нужна выпуклая форма или простой коллайдер.");
            }

            if (collider.enabled && collider.gameObject.activeInHierarchy)
                _unsupported.Add(collider);
        }

        private void CheckFireContacts()
        {
            if (_fires.Count == 0 || _unsupported.Count == 0)
                return;

            // Query the physics scene without calling ClosestPoint or simulating a frame.
            var hits = new Collider[256];
            foreach (FireAreaAdvanced fire in _fires)
            {
                using var data = new SerializedObject(fire);
                if (data.FindProperty("_contactDamageEffects").objectReferenceValue == null &&
                    data.FindProperty("_burnDotEffects").objectReferenceValue == null)
                    continue;

                var physics = fire.gameObject.scene.GetPhysicsScene();
                if (!physics.IsValid())
                    continue;

                float radius = Mathf.Max(0.1f, fire.maxRadius);
                int count;
                while (true)
                {
                    count = physics.OverlapSphere(fire.transform.position, radius, hits,
                        fire.targetMask.value, QueryTriggerInteraction.Collide);
                    if (count < hits.Length)
                        break;
                    Array.Resize(ref hits, hits.Length * 2);
                }

                for (int i = 0; i < count; i++)
                {
                    Collider other = hits[i];
                    if (other == null || !_unsupported.Remove(other))
                        continue;

                    Report(other.gameObject, "Огонь и ClosestPoint",
                        $"В радиусе «{fire.name}» ({radius:0.##} м). Форма {other.GetType().Name} не поддерживает ClosestPoint.",
                        true, fire.gameObject);
                }
            }
        }

        private void CheckBreakable(BreakableObject item)
        {
            using var data = new SerializedObject(item);
            var intact = data.FindProperty("_intactRoot").objectReferenceValue as GameObject;
            var fragments = data.FindProperty("_fragmentsRoot").objectReferenceValue as GameObject;
            var remains = data.FindProperty("_brokenRemainsRoot").objectReferenceValue as GameObject;
            if (intact == item.gameObject || fragments == item.gameObject || remains == item.gameObject)
                Report(item.gameObject, "Разрушаемые объекты", "Ссылка на корень модели указывает на сам BreakableObject.", true);
            if (intact != null && fragments != null && fragments.transform.IsChildOf(intact.transform))
                Report(item.gameObject, "Разрушаемые объекты", "Fragments Root отключится вместе с Intact Root.", true);
            if (remains != null && (Overlaps(remains, intact) || Overlaps(remains, fragments)))
                Report(item.gameObject, "Разрушаемые объекты", "Broken Remains Root должен быть отдельной веткой.", true);
        }

        private static bool Overlaps(GameObject first, GameObject second) =>
            second != null && (first.transform.IsChildOf(second.transform) || second.transform.IsChildOf(first.transform));
    }
}
