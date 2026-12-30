using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Failsafe.Editor
{
    internal sealed class SceneValidatorWindow : EditorWindow
    {
        private const int PageSize = 25;
        private readonly HashSet<string> _collapsed = new();
        private readonly Dictionary<string, int> _limits = new();
        private List<SceneIssue> _issues;
        private IGrouping<string, SceneIssue>[] _groups;
        private Vector2 _scroll;
        private Scene _scene;
        private bool _allLoaded;
        private bool _showWarnings = true;
        private bool _showInactive = true;
        private bool _stale;
        private int _errors;
        private string _search = "";

        [MenuItem("Failsafe/Optimization/Scene Validator")]
        private static void Open()
        {
            var window = GetWindow<SceneValidatorWindow>("Scene Validator");
            window.minSize = new Vector2(560, 320);
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += MarkStale;
            EditorSceneManager.sceneDirtied += OnSceneDirtied;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= MarkStale;
            EditorSceneManager.sceneDirtied -= OnSceneDirtied;
        }

        private void OnHierarchyChange() => MarkStale();

        private void OnSceneDirtied(Scene scene)
        {
            if (_allLoaded || scene == _scene)
                MarkStale();
        }

        private void MarkStale()
        {
            _stale = true;
            Repaint();
        }

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                EditorGUILayout.HelpBox("Откройте сцену в Edit Mode вне режима редактирования префаба.", MessageType.Info);
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || !active.isLoaded)
                return;

            if (_scene != active)
            {
                _scene = active;
                _issues = null;
            }

            EditorGUILayout.LabelField("Проверка сцены", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool all = EditorGUILayout.ToggleLeft("Все загруженные сцены", _allLoaded, GUILayout.Width(188));
                if (all != _allLoaded)
                {
                    _allLoaded = all;
                    _issues = null;
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Проверить", GUILayout.Width(130)))
                    Scan();
            }

            EditorGUILayout.LabelField(_allLoaded ? "Общая проверка открытых сцен" : active.name);
            if (_issues == null)
            {
                EditorGUILayout.HelpBox("Проверка не изменяет сцену. Включает неактивные объекты и вложенные префабы.", MessageType.Info);
                return;
            }

            if (_stale)
                EditorGUILayout.HelpBox("Сцена менялась. Обновите результаты кнопкой «Проверить».", MessageType.Warning);

            EditorGUILayout.LabelField($"Ошибок — {_errors}     Предупреждений — {_issues.Count - _errors}");
            if (_issues.Count == 0)
            {
                EditorGUILayout.HelpBox("По проверенным правилам проблем не найдено.", MessageType.Info);
                return;
            }

            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                _showWarnings = EditorGUILayout.ToggleLeft("Предупреждения", _showWarnings, GUILayout.Width(140));
                _showInactive = EditorGUILayout.ToggleLeft("Неактивные", _showInactive, GUILayout.Width(110));
            }
            if (EditorGUI.EndChangeCheck() || _groups == null)
                Filter();

            if (_groups.Length == 0)
                EditorGUILayout.LabelField("Нет результатов для выбранного фильтра.");

            using (var view = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = view.scrollPosition;
                foreach (var group in _groups)
                    DrawGroup(group);
            }
        }

        private void Scan()
        {
            var scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !EditorSceneManager.IsPreviewScene(scene) && (_allLoaded || scene == _scene))
                    scenes.Add(scene);
            }

            _issues = SceneValidator.Scan(scenes);
            _errors = _issues.Count(issue => !issue.Warning);
            _stale = false;
            Filter();
        }

        private void Filter()
        {
            _scroll = Vector2.zero;
            _limits.Clear();
            _groups = _issues.Where(issue => (_showWarnings || !issue.Warning) &&
                    (_showInactive || !issue.Inactive) &&
                    (string.IsNullOrWhiteSpace(_search) || Matches(issue.Group) || Matches(issue.Path) || Matches(issue.Message)))
                .OrderBy(issue => issue.Warning)
                .ThenBy(issue => issue.Path, StringComparer.OrdinalIgnoreCase)
                .GroupBy(issue => issue.Group)
                .OrderBy(group => group.All(issue => issue.Warning))
                .ThenBy(group => group.Key)
                .ToArray();
        }

        private bool Matches(string value) => value.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;

        private void DrawGroup(IGrouping<string, SceneIssue> group)
        {
            int count = group.Count();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                bool expanded = EditorGUILayout.Foldout(!_collapsed.Contains(group.Key),
                    $"{group.Key} ({count})", true);
                if (expanded)
                    _collapsed.Remove(group.Key);
                else
                    _collapsed.Add(group.Key);

                if (GUILayout.Button("Выделить группу", EditorStyles.toolbarButton, GUILayout.Width(126)))
                {
                    var targets = group.Select(issue => issue.Target).Where(target => target != null).Distinct().ToArray();
                    if (targets.Length != 0)
                    {
                        Selection.objects = targets;
                        EditorGUIUtility.PingObject(targets[0]);
                    }
                }
            }

            if (_collapsed.Contains(group.Key))
                return;

            if (!_limits.TryGetValue(group.Key, out int limit))
                limit = PageSize;

            foreach (SceneIssue issue in group.Take(limit))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string status = issue.Warning ? "Предупреждение" : "Ошибка";
                        if (issue.Inactive)
                            status += " · неактивен";
                        GUILayout.Label(status, EditorStyles.boldLabel);
                        GUILayout.FlexibleSpace();
                        if (issue.Related != null && issue.Related != issue.Target)
                            DrawTarget(issue.Related, "Связанный объект");
                        DrawTarget(issue.Target, "Показать");
                    }

                    EditorGUILayout.LabelField(issue.Path, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField(issue.Message, EditorStyles.wordWrappedLabel);
                }
            }

            if (count > limit && GUILayout.Button($"Показать ещё {Math.Min(PageSize, count - limit)}"))
                _limits[group.Key] = limit + PageSize;
        }

        private static void DrawTarget(GameObject target, string label)
        {
            using (new EditorGUI.DisabledScope(target == null))
            {
                if (GUILayout.Button(target != null ? label : "Удалён", EditorStyles.miniButton))
                {
                    Selection.activeGameObject = target;
                    EditorGUIUtility.PingObject(target);
                }
            }
        }
    }
}
