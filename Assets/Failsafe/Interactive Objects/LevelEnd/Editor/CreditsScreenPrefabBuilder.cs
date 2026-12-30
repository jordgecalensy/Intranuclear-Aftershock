using System;
using UnityEditor;
using UnityEngine;

namespace Failsafe.LevelEnd.Editor
{
    public static class CreditsScreenPrefabBuilder
    {
        private const string FolderPath = "Assets/Failsafe/Interactive Objects/LevelEnd";
        private const string DocumentTexturePath = FolderPath + "/CreditsDocument.png";
        private const string CreditsPrefabPath = FolderPath + "/CreditsScreen.prefab";
        private const string LevelEndTriggerPrefabPath = FolderPath + "/LevelEndTrigger.prefab";

        private const float ReferenceWidth = 2000f;
        private const float ReferenceHeight = 1125f;
        private const float CheckboxLeftPx = 52.8f;
        private const float CheckboxRightPx = 92.8f;
        private const float CheckmarkInsetNormalized = 10f / 64f;
        private const float HitboxExpandPadding = -14f;

        private static readonly (string Name, float TopPx, float BottomPx)[] CheckboxLayout =
        {
            ("Checkbox_Intro", 186.0f, 226.0f),
            ("Checkbox_Departments", 319.16f, 359.16f),
            ("Checkbox_Subcontractors", 761.52f, 801.52f),
            ("Checkbox_Outro", 942.95f, 982.95f)
        };

        [MenuItem("Tools/Failsafe/Level End/Rebuild Credits Screen Prefab")]
        public static void BuildAll()
        {
            Texture2D documentTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(DocumentTexturePath);
            if (documentTexture == null)
                throw new InvalidOperationException($"Missing credits document texture at '{DocumentTexturePath}'.");

            GameObject creditsPrefab = BuildCreditsPrefab(documentTexture);
            WireLevelEndTriggerPrefab(creditsPrefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CreditsScreenPrefabBuilder] Built '{CreditsPrefabPath}' and wired '{LevelEndTriggerPrefabPath}'.");
        }

        private static GameObject BuildCreditsPrefab(Texture2D documentTexture)
        {
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer < 0)
                uiLayer = 5;

            var root = new GameObject("CreditsScreen", typeof(RectTransform), typeof(CanvasGroup), typeof(CreditsScreenView));
            root.layer = uiLayer;

            try
            {
                var rootRect = root.GetComponent<RectTransform>();
                Stretch(rootRect);

                CanvasGroup group = root.GetComponent<CanvasGroup>();
                group.alpha = 1f;
                group.interactable = true;
                group.blocksRaycasts = true;

                RectTransform backdropRect = CreateChildRect(rootRect, "Backdrop", uiLayer);
                Stretch(backdropRect);
                var backdropImage = backdropRect.gameObject.AddComponent<UnityEngine.UI.Image>();
                backdropImage.color = Color.black;
                backdropImage.raycastTarget = true;

                RectTransform documentRect = CreateChildRect(rootRect, "DocumentFrame", uiLayer);
                Stretch(documentRect);
                var documentImage = documentRect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
                documentImage.texture = documentTexture;
                documentImage.color = Color.white;
                documentImage.raycastTarget = false;

                var aspectFitter = documentRect.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
                aspectFitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent;
                aspectFitter.aspectRatio = documentTexture.height > 0
                    ? (float)documentTexture.width / documentTexture.height
                    : ReferenceWidth / ReferenceHeight;

                var checkboxes = new CreditsCheckbox[CheckboxLayout.Length];
                var buttons = new UnityEngine.UI.Button[CheckboxLayout.Length];

                for (int i = 0; i < CheckboxLayout.Length; i++)
                {
                    var (name, topPx, bottomPx) = CheckboxLayout[i];
                    RectTransform boxRect = CreateChildRect(documentRect, name, uiLayer);
                    boxRect.anchorMin = new Vector2(CheckboxLeftPx / ReferenceWidth, 1f - bottomPx / ReferenceHeight);
                    boxRect.anchorMax = new Vector2(CheckboxRightPx / ReferenceWidth, 1f - topPx / ReferenceHeight);
                    boxRect.offsetMin = Vector2.zero;
                    boxRect.offsetMax = Vector2.zero;

                    var hitImage = boxRect.gameObject.AddComponent<UnityEngine.UI.Image>();
                    hitImage.color = new Color32(0, 0, 0, 1);
                    hitImage.raycastTarget = true;
                    hitImage.raycastPadding = new Vector4(
                        HitboxExpandPadding,
                        HitboxExpandPadding,
                        HitboxExpandPadding,
                        HitboxExpandPadding);
                    if (boxRect.TryGetComponent(out CanvasRenderer hitRenderer))
                        hitRenderer.cullTransparentMesh = false;

                    var button = boxRect.gameObject.AddComponent<UnityEngine.UI.Button>();
                    button.targetGraphic = hitImage;
                    button.transition = UnityEngine.UI.Selectable.Transition.None;

                    RectTransform checkmarkRect = CreateChildRect(boxRect, "Checkmark", uiLayer);
                    checkmarkRect.anchorMin = new Vector2(CheckmarkInsetNormalized, CheckmarkInsetNormalized);
                    checkmarkRect.anchorMax = new Vector2(1f - CheckmarkInsetNormalized, 1f - CheckmarkInsetNormalized);
                    checkmarkRect.offsetMin = Vector2.zero;
                    checkmarkRect.offsetMax = Vector2.zero;

                    var checkmarkImage = checkmarkRect.gameObject.AddComponent<UnityEngine.UI.Image>();
                    checkmarkImage.color = CreditsCheckbox.DefaultUncheckedColor;
                    checkmarkImage.raycastTarget = false;

                    var checkbox = boxRect.gameObject.AddComponent<CreditsCheckbox>();
                    checkbox.Configure(checkmarkImage);

                    checkboxes[i] = checkbox;
                    buttons[i] = button;
                }

                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].navigation = new UnityEngine.UI.Navigation
                    {
                        mode = UnityEngine.UI.Navigation.Mode.Explicit,
                        selectOnUp = buttons[(i - 1 + buttons.Length) % buttons.Length],
                        selectOnDown = buttons[(i + 1) % buttons.Length]
                    };
                }

                var view = root.GetComponent<CreditsScreenView>();
                view.Configure(documentImage, aspectFitter, checkboxes);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, CreditsPrefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"Failed to save prefab at '{CreditsPrefabPath}'.");

                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void WireLevelEndTriggerPrefab(GameObject creditsPrefab)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(LevelEndTriggerPrefabPath);
            if (contents == null)
                throw new InvalidOperationException($"Failed to load prefab at '{LevelEndTriggerPrefabPath}'.");

            try
            {
                var trigger = contents.GetComponent<LevelEndTrigger>();
                if (trigger == null)
                    throw new InvalidOperationException($"'{LevelEndTriggerPrefabPath}' is missing {nameof(LevelEndTrigger)}.");

                var serialized = new SerializedObject(trigger);
                serialized.FindProperty("_creditsPrefab").objectReferenceValue = creditsPrefab.GetComponent<RectTransform>();
                serialized.FindProperty("_returnToMainMenu").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(contents, LevelEndTriggerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static RectTransform CreateChildRect(Transform parent, string name, int layer)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = layer;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }
    }
}
