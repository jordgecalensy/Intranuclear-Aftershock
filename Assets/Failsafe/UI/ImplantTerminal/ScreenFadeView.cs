using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.UI.Terminal
{
    public sealed class ScreenFadeView : MonoBehaviour
    {
        private CanvasGroup _group;

        public static ScreenFadeView Create(float initialAlpha = 0f)
        {
            var root = new GameObject("ProcedureFade", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasGroup), typeof(ScreenFadeView));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var image = new GameObject("Black", typeof(RectTransform), typeof(Image));
            var rect = image.GetComponent<RectTransform>();
            rect.SetParent(root.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            image.GetComponent<Image>().color = Color.black;
            image.GetComponent<Image>().raycastTarget = false;
            var view = root.GetComponent<ScreenFadeView>();
            view._group = root.GetComponent<CanvasGroup>();
            view._group.alpha = Mathf.Clamp01(initialAlpha);
            view._group.interactable = false;
            view._group.blocksRaycasts = false;
            return view;
        }

        public IEnumerator FadeTo(float alpha, float seconds)
        {
            float start = _group.alpha;
            for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
            {
                _group.alpha = Mathf.Lerp(start, alpha, elapsed / seconds);
                yield return null;
            }
            _group.alpha = alpha;
        }
    }
}
