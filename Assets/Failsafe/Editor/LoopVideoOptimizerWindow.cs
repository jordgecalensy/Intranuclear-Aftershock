using System.Collections.Generic;
using System.Linq;
using Failsafe.Optimization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace Failsafe.Editor
{
    public sealed class LoopVideoOptimizerWindow : EditorWindow
    {
        private Vector2 _scroll;
        private bool _selectionOnly;
        private bool _dirty = true;
        private Scene _scope;
        private VideoPlayer[] _players = System.Array.Empty<VideoPlayer>();

        [MenuItem("Failsafe/Optimization/Looping Videos")]
        private static void Open() => GetWindow<LoopVideoOptimizerWindow>("Looping Videos");

        private void OnEnable()
        {
            _dirty = true;
            Undo.undoRedoPerformed += Refresh;
        }

        private void OnDisable() => Undo.undoRedoPerformed -= Refresh;

        private void OnInspectorUpdate()
        {
            if (Application.isPlaying)
                Repaint();
        }

        private void OnHierarchyChange() => Refresh();
        private void OnSelectionChange() => Refresh();
        private void Refresh()
        {
            _dirty = true;
            Repaint();
        }

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _dirty = true;
                int outputs = LoopVideoPool.ActiveOutputCount;
                int activeStreamCount = LoopVideoPool.ActiveStreamCount;
                EditorGUILayout.LabelField("Shared loops across loaded scenes", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Active outputs", outputs.ToString());
                EditorGUILayout.LabelField("Shared players", activeStreamCount.ToString());
                EditorGUILayout.LabelField("Players avoided", (outputs - activeStreamCount).ToString());
                EditorGUILayout.HelpBox("Edit links outside Play Mode.", MessageType.Info);
                return;
            }

            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            Scene scene = stage != null ? stage.scene : SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
                return;

            EditorGUILayout.LabelField(stage != null ? stage.assetPath : scene.name, EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            _selectionOnly = EditorGUILayout.ToggleLeft("Selected hierarchies only", _selectionOnly);
            if (EditorGUI.EndChangeCheck())
                _dirty = true;
            if (GUILayout.Button("Refresh", GUILayout.Width(76)))
                _dirty = true;
            EditorGUILayout.EndHorizontal();

            if (_dirty || _scope != scene)
            {
                _scope = scene;
                var roots = _selectionOnly ? Selection.gameObjects : scene.GetRootGameObjects();
                _players = roots.Where(root => root.scene == scene)
                    .SelectMany(root => root.GetComponentsInChildren<VideoPlayer>(true))
                    .Distinct().ToArray();
                _dirty = false;
            }

            var available = _players.Where(player => player != null).ToArray();
            var eligible = available.Where(SharedLoopVideo.CanShare).ToArray();
            var groups = eligible.GroupBy(LoopVideoPool.KeyFor).OrderByDescending(group => group.Count()).ToArray();
            int active = eligible.Count(player => player.isActiveAndEnabled);
            int estimatedStreamCount = groups.Count(group => group.Any(player => player.isActiveAndEnabled));
            EditorGUILayout.LabelField($"Eligible {eligible.Length} / {available.Length}    Active {active}    With sharing {estimatedStreamCount}");
            EditorGUILayout.HelpBox(
                "Each group plays in sync. Use only for silent, automatic material loops without per-object playback controls. " +
                "Counts reflect current active objects. Applying also includes inactive variants. Changes support Undo.",
                MessageType.Info);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var group in groups)
            {
                VideoPlayer[] members = group.ToArray();
                int shared = members.Count(p => p.TryGetComponent<SharedLoopVideo>(out _));
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.ObjectField(group.Key.Clip, typeof(VideoClip), false);
                EditorGUILayout.LabelField($"{members.Length} players, {shared} linked    {group.Key.Speed:0.##}x    {group.Key.Clock}");
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Select"))
                    Selection.objects = members.Select(p => p.gameObject).ToArray();
                using (new EditorGUI.DisabledScope(shared == members.Length))
                    if (GUILayout.Button("Link group"))
                        Link(members);
                using (new EditorGUI.DisabledScope(shared == 0))
                    if (GUILayout.Button("Unlink"))
                        Unlink(members);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndScrollView();

            var duplicates = groups.Where(group => group.Count() > 1).SelectMany(group => group).ToArray();
            using (new EditorGUI.DisabledScope(!duplicates.Any(p => !p.TryGetComponent<SharedLoopVideo>(out _))))
                if (GUILayout.Button("Link all duplicate groups"))
                    Link(duplicates);
            using (new EditorGUI.DisabledScope(!available.Any(p => p.TryGetComponent<SharedLoopVideo>(out _))))
                if (GUILayout.Button("Unlink all in scope"))
                    Unlink(available);
        }

        private static void Link(IEnumerable<VideoPlayer> players)
        {
            Undo.SetCurrentGroupName("Link looping videos");
            foreach (VideoPlayer player in players)
                if (!player.TryGetComponent<SharedLoopVideo>(out _))
                    Undo.AddComponent<SharedLoopVideo>(player.gameObject);
        }

        private static void Unlink(IEnumerable<VideoPlayer> players)
        {
            Undo.SetCurrentGroupName("Unlink looping videos");
            foreach (VideoPlayer player in players)
                if (player.TryGetComponent(out SharedLoopVideo link))
                    Undo.DestroyObjectImmediate(link);
        }
    }
}
