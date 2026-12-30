using System.Collections.Generic;
using Failsafe.UI.Terminal;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Failsafe.LevelEnd.Tests
{
    [TestFixture]
    public sealed class CreditsScreenTests
    {
        private const string CreditsPrefabPath = "Assets/Failsafe/Interactive Objects/LevelEnd/CreditsScreen.prefab";
        private const string LevelEndTriggerPrefabPath = "Assets/Failsafe/Interactive Objects/LevelEnd/LevelEndTrigger.prefab";

        private readonly List<Object> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    Object.DestroyImmediate(_spawned[i]);
            }

            _spawned.Clear();
        }

        [Test]
        public void CreditsScreenPrefab_HasValidHierarchyLayoutAndReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CreditsPrefabPath);
            Assert.That(prefab, Is.Not.Null, $"Expected prefab at {CreditsPrefabPath}");

            GameObject canvasGo = CreateTestCanvas();
            GameObject instance = Object.Instantiate(prefab, canvasGo.transform, false);
            _spawned.Add(instance);

            var view = instance.GetComponent<CreditsScreenView>();
            Assert.That(view, Is.Not.Null);
            Assert.That(view.TotalCount, Is.EqualTo(4));
            Assert.That(view.CheckedCount, Is.EqualTo(0));
            Assert.That(view.AreAllChecked, Is.False);
            Assert.That(view.IsCompleted, Is.False);

            var rawImage = instance.GetComponentInChildren<UnityEngine.UI.RawImage>(true);
            Assert.That(rawImage, Is.Not.Null);
            Assert.That(rawImage.texture, Is.Not.Null, "Credits document texture must be assigned.");
            Assert.That(rawImage.raycastTarget, Is.False, "Document image must not block checkbox raycasts.");

            var aspect = rawImage.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            Assert.That(aspect, Is.Not.Null);
            Assert.That(aspect.aspectMode, Is.EqualTo(UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent));
            Assert.That(aspect.aspectRatio, Is.EqualTo(16f / 9f).Within(0.001f));

            Canvas.ForceUpdateCanvases();

            for (int i = 0; i < view.Checkboxes.Count; i++)
            {
                CreditsCheckbox box = view.Checkboxes[i];
                Assert.That(box, Is.Not.Null);
                Assert.That(box.Button, Is.Not.Null);
                Assert.That(box.CheckmarkImage, Is.Not.Null);
                Assert.That(box.CheckmarkImage.raycastTarget, Is.False);
                Assert.That(box.CheckmarkImage.color.a, Is.EqualTo(0f).Within(0.001f));

                var boxRect = (RectTransform)box.transform;
                Assert.That(boxRect.rect.width, Is.GreaterThan(0f));
                Assert.That(boxRect.rect.height, Is.GreaterThan(0f));

                var markRect = (RectTransform)box.CheckmarkImage.transform;
                Assert.That(markRect.rect.width, Is.GreaterThan(0f));
                Assert.That(markRect.rect.height, Is.GreaterThan(0f));
                Assert.That(markRect.rect.width, Is.LessThan(boxRect.rect.width));
                Assert.That(boxRect.rect.width, Is.EqualTo(boxRect.rect.height).Within(0.05f),
                    $"Checkbox {i} must remain square.");
                Assert.That(markRect.rect.width, Is.EqualTo(markRect.rect.height).Within(0.05f),
                    $"Checkmark {i} must remain square.");
            }
        }

        [Test]
        public void CreditsScreenView_TogglingCheckboxesCompletesOnlyWhenAllFourAreChecked()
        {
            CreditsScreenView view = InstantiateCreditsScreen();

            int completedCalls = 0;
            var changedLog = new List<(int Index, bool Checked)>();
            view.CheckboxChanged += (index, state) => changedLog.Add((index, state));
            view.AllCheckedCompleted += () => completedCalls++;

            // Check in arbitrary order and verify unchecking works before all 4 are confirmed.
            view.Checkboxes[2].Button.onClick.Invoke();
            Assert.That(view.CheckedCount, Is.EqualTo(1));
            Assert.That(view.Checkboxes[2].IsChecked, Is.True);
            Assert.That(view.Checkboxes[2].CheckmarkImage.color, Is.EqualTo(CreditsCheckbox.DefaultCheckedColor));
            Assert.That(view.IsCompleted, Is.False);

            view.Checkboxes[2].Button.onClick.Invoke();
            Assert.That(view.CheckedCount, Is.EqualTo(0));
            Assert.That(view.Checkboxes[2].IsChecked, Is.False);
            Assert.That(view.Checkboxes[2].CheckmarkImage.color.a, Is.EqualTo(0f).Within(0.001f));

            view.Checkboxes[3].Button.onClick.Invoke();
            view.Checkboxes[0].Button.onClick.Invoke();
            view.Checkboxes[2].Button.onClick.Invoke();
            Assert.That(view.CheckedCount, Is.EqualTo(3));
            Assert.That(completedCalls, Is.EqualTo(0));
            Assert.That(view.IsCompleted, Is.False);

            // Checking the final remaining box completes and locks further toggles.
            view.Checkboxes[1].Button.onClick.Invoke();
            Assert.That(view.CheckedCount, Is.EqualTo(4));
            Assert.That(view.AreAllChecked, Is.True);
            Assert.That(view.IsCompleted, Is.True);
            Assert.That(completedCalls, Is.EqualTo(1));
            Assert.That(view.IsInteractable, Is.False);

            // Clicking again after completion must not uncheck or re-trigger completion.
            view.Checkboxes[0].Toggle();
            Assert.That(view.CheckedCount, Is.EqualTo(4));
            Assert.That(completedCalls, Is.EqualTo(1));
            Assert.That(changedLog.Count, Is.EqualTo(6));
        }

        [Test]
        public void CreditsCheckbox_HoverAndPointerSelectionStatesBehaveCleanly()
        {
            CreditsScreenView view = InstantiateCreditsScreen();
            CreditsCheckbox box = view.Checkboxes[0];

            box.OnPointerEnter(null);
            Assert.That(box.CheckmarkImage.color, Is.EqualTo(CreditsCheckbox.DefaultHoverColor));

            box.OnPointerDown(null);
            Assert.That(box.CheckmarkImage.color, Is.EqualTo(CreditsCheckbox.DefaultPressedColor));

            // Simulate pointer selection followed by pointer exit while still unchecked:
            // pointer-acquired focus should not leave a stuck hover preview.
            box.OnSelect(null);
            box.OnPointerUp(null);
            box.OnPointerExit(null);
            Assert.That(box.CheckmarkImage.color, Is.EqualTo(CreditsCheckbox.DefaultUncheckedColor));

            // Keyboard/gamepad focus (without pointer down) should highlight the checkbox.
            box.OnDeselect(null);
            box.OnSelect(null);
            Assert.That(box.CheckmarkImage.color, Is.EqualTo(CreditsCheckbox.DefaultHoverColor));
        }

        [Test]
        public void LevelEndTriggerPrefab_ReferencesCreditsScreenAndPreparesInteractiveFadeCanvas()
        {
            GameObject triggerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LevelEndTriggerPrefabPath);
            GameObject creditsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CreditsPrefabPath);
            Assert.That(triggerPrefab, Is.Not.Null);
            Assert.That(creditsPrefab, Is.Not.Null);

            var trigger = triggerPrefab.GetComponent<LevelEndTrigger>();
            Assert.That(trigger, Is.Not.Null);

            var serialized = new SerializedObject(trigger);
            var creditsRef = serialized.FindProperty("_creditsPrefab").objectReferenceValue as RectTransform;
            Assert.That(creditsRef, Is.Not.Null);
            Assert.That(creditsRef.GetComponent<CreditsScreenView>(), Is.Not.Null);
            Assert.That(serialized.FindProperty("_returnToMainMenu").boolValue, Is.True);

            ScreenFadeView fade = ScreenFadeView.Create();
            _spawned.Add(fade.gameObject);
            LevelEndTrigger.PrepareFadeCanvasForCredits(fade);

            var scaler = fade.GetComponent<UnityEngine.UI.CanvasScaler>();
            var raycaster = fade.GetComponent<UnityEngine.UI.GraphicRaycaster>();
            var group = fade.GetComponent<CanvasGroup>();
            Assert.That(scaler, Is.Not.Null);
            Assert.That(scaler.uiScaleMode, Is.EqualTo(UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(raycaster, Is.Not.Null);
            Assert.That(group.interactable, Is.True);
            Assert.That(group.blocksRaycasts, Is.True);
        }

        private CreditsScreenView InstantiateCreditsScreen()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CreditsPrefabPath);
            GameObject canvasGo = CreateTestCanvas();
            GameObject instance = Object.Instantiate(prefab, canvasGo.transform, false);
            _spawned.Add(instance);
            var view = instance.GetComponent<CreditsScreenView>();
            view.ResetProgress();
            return view;
        }

        private GameObject CreateTestCanvas()
        {
            var go = new GameObject("TestCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler),
                typeof(UnityEngine.UI.GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _spawned.Add(go);
            return go;
        }
    }
}
