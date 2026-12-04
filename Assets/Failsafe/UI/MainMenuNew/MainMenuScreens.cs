using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.UI.MainMenuNew
{
    internal sealed class MainMenuScreens
    {
        private static readonly Color Orange = new Color32(221, 104, 21, 255);
        private static readonly Color Ink = new Color32(13, 11, 9, 255);
        private static readonly Color WarmWhite = new Color32(249, 237, 215, 255);
        private static readonly float[] MarkerSpeeds = { 0.19f, 0.36f, 0.58f };
        private static readonly float[] MarkerWidths = { 0.016f, 0.009f, 0.005f };

        private readonly TMP_FontAsset _font;
        private readonly string[] _tips;
        private readonly System.Random _tipRandom = new();
        private readonly float _tipInterval;
        private readonly Image _titleDot;
        private readonly TMP_Text _loadingStatus;
        private readonly TMP_Text _tipText;
        private readonly RectTransform[] _markers = new RectTransform[3];
        private readonly AspectRatioFitter _videoAspect;
        private readonly RectTransform _modal;
        private readonly TMP_Text _modalTitle;
        private readonly TMP_Text _modalMessage;
        private readonly MenuChoiceButton _affirmative;
        private readonly MenuChoiceButton _negative;
        private int _tipIndex = -1;
        private float _nextTip;
        private float _loadingStarted;

        public GameObject Title { get; }
        public GameObject Loading { get; }
        public GameObject Video { get; }
        public RawImage VideoImage { get; }
        public bool ModalVisible => _modal.gameObject.activeSelf;

        public MainMenuScreens(
            Transform canvas,
            TMP_FontAsset font,
            Texture2D background,
            Texture2D titleBackground,
            Texture2D titleScanlines,
            Texture2D logo,
            Texture2D scanlines,
            string[] tips,
            float tipInterval,
            Action leaveTitle,
            Action confirm,
            Action cancel)
        {
            _font = font;
            _tips = tips;
            _tipInterval = Mathf.Max(0.5f, tipInterval);

            RectTransform title = CreateScreen(canvas, "Press Any Button", null);
            Title = title.gameObject;
            if (titleBackground != null)
                Picture(Place(title, "Background", 0f, 0f, 1f, 1f), titleBackground, Color.white);
            if (background != null)
                Picture(Place(title, "Glitch", 0f, 0f, 1f, 1f), background, Color.white);
            if (titleScanlines != null)
                Picture(Place(title, "Scanlines", 0f, 0f, 1f, 1f), titleScanlines, Color.white);
            if (logo != null)
            {
                RectTransform logoFrame = Place(title, "Logo frame", 0.2625f, 0.445f, 0.7375f, 0.6275f);
                var logoImage = Picture(Place(logoFrame, "Aftershock logo", 0f, 0f, 1f, 1f), logo, Color.white);
                var logoAspect = logoImage.gameObject.AddComponent<AspectRatioFitter>();
                logoAspect.aspectRatio = (float)logo.width / logo.height;
                logoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            }

            Text(title, "Press any button", 32, Orange, TextAlignmentOptions.Center,
                0.2f, 0.279f, 0.8f, 0.353f);
            RectTransform dot = Place(title, "Blinking indicator", 0.297f, 0f, 0.297f, 0f);
            dot.pivot = new Vector2(0.5f, 0f);
            dot.anchoredPosition = new Vector2(0f, 3f);
            dot.sizeDelta = new Vector2(22f, 16f);
            _titleDot = Fill(dot, Orange);
            var titleButton = title.gameObject.AddComponent<Button>();
            titleButton.transition = Selectable.Transition.None;
            titleButton.navigation = new Navigation { mode = Navigation.Mode.None };
            titleButton.onClick.AddListener(() => leaveTitle());

            RectTransform loading = CreateScreen(canvas, "Loading", background);
            Loading = loading.gameObject;
            Frame(Place(loading, "Loading frame", 0.014f, 0.022f, 0.986f, 0.978f), Orange);
            _loadingStatus = Text(loading, "LOADING", 36, Orange, TextAlignmentOptions.Left,
                0.038f, 0.85f, 0.86f, 0.94f);
            _tipText = Text(loading, string.Empty, 28, WarmWhite, TextAlignmentOptions.Left,
                0.038f, 0.135f, 0.962f, 0.215f);
            RectTransform track = Place(loading, "Loading track", 0.038f, 0.058f, 0.962f, 0.117f);
            Fill(track, new Color32(19, 14, 10, 230));
            Frame(track, Orange);
            var lane = Place(track, "Marker lane", 0.003f, 0.075f, 0.997f, 0.925f);
            lane.gameObject.AddComponent<RectMask2D>();
            for (int i = 0; i < _markers.Length; i++)
            {
                _markers[i] = Place(lane, $"Marker {i + 1}", 0f, 0f, MarkerWidths[i], 1f);
                Fill(_markers[i], Color.Lerp(Orange, WarmWhite, i * 0.15f));
            }

            RectTransform video = CreateScreen(canvas, "Prologue", null);
            video.GetComponent<Image>().color = Color.black;
            Video = video.gameObject;
            RectTransform movie = Place(video, "Video", 0f, 0f, 1f, 1f);
            VideoImage = Picture(movie, null, Color.white);
            _videoAspect = movie.gameObject.AddComponent<AspectRatioFitter>();
            _videoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            _modal = Place(canvas, "Confirmation", 0f, 0f, 1f, 1f);
            Fill(_modal, new Color32(0, 0, 0, 150), true);
            RectTransform panel = Place(_modal, "Window", 0.31f, 0.265f, 0.69f, 0.735f);
            Fill(panel, Ink);
            Picture(Place(panel, "Scanlines", 0f, 0f, 1f, 0.75f), scanlines, new Color(1f, 0.8f, 0.58f, 0.16f));
            RectTransform header = Place(panel, "Header", 0f, 0.75f, 1f, 1f);
            Fill(header, Orange);
            Frame(panel, Orange);
            _modalTitle = Text(header, string.Empty, 64, Ink, TextAlignmentOptions.Left,
                0.075f, 0f, 0.94f, 1f);
            _modalMessage = Text(panel, string.Empty, 29, Orange, TextAlignmentOptions.TopLeft,
                0.075f, 0.35f, 0.94f, 0.69f);
            _affirmative = Choice(panel, "Yes", 0.25f, 0.375f, confirm);
            _negative = Choice(panel, "No", 0.095f, 0.22f, cancel);

            _affirmative.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnDown = _negative, selectOnUp = _negative
            };
            _negative.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnUp = _affirmative, selectOnDown = _affirmative
            };
            _modal.gameObject.SetActive(false);
            Loading.SetActive(false);
            Video.SetActive(false);
        }

        public void ShowLoading(string status)
        {
            if (!Loading.activeSelf)
            {
                _loadingStarted = Time.unscaledTime;
                ChangeTip();
                Loading.SetActive(true);
            }

            _loadingStatus.text = status;
        }

        public void ShowVideo(Texture videoTexture)
        {
            VideoImage.texture = videoTexture;
            _videoAspect.aspectRatio = (float)videoTexture.width / videoTexture.height;
            Video.SetActive(true);
            Loading.SetActive(false);
        }

        public void ShowModal(string title, string message, string affirmative, string negative)
        {
            _modalTitle.text = title;
            _modalMessage.text = message;
            _affirmative.SetCaption(affirmative);
            _negative.SetCaption(negative);
            _affirmative.gameObject.SetActive(!string.IsNullOrEmpty(affirmative));
            _modal.SetAsLastSibling();
            _modal.gameObject.SetActive(true);
            _negative.Select();
        }

        public void HideModal() => _modal.gameObject.SetActive(false);

        public void Tick()
        {
            if (Title.activeSelf)
                _titleDot.enabled = Time.unscaledTime % 1f < 0.55f;

            if (!Loading.activeSelf)
                return;

            float elapsed = Time.unscaledTime - _loadingStarted;
            for (int i = 0; i < _markers.Length; i++)
            {
                float width = MarkerWidths[i];
                float x = Mathf.Repeat(elapsed * MarkerSpeeds[i] + i * 0.19f, 1f + width) - width;
                _markers[i].anchorMin = new Vector2(x, 0f);
                _markers[i].anchorMax = new Vector2(x + width, 1f);
            }

            if (Time.unscaledTime >= _nextTip)
                ChangeTip();
        }

        private void ChangeTip()
        {
            if (_tips.Length == 0)
                return;

            int next = _tipRandom.Next(_tips.Length);
            if (_tips.Length > 1 && next == _tipIndex)
                next = (next + _tipRandom.Next(1, _tips.Length)) % _tips.Length;

            _tipIndex = next;
            _tipText.text = _tips[next];
            _nextTip = Time.unscaledTime + _tipInterval;
        }

        private RectTransform CreateScreen(Transform canvas, string name, Texture2D background)
        {
            RectTransform screen = Place(canvas, name, 0f, 0f, 1f, 1f);
            Fill(screen, Ink, true);
            if (background != null)
            {
                Picture(Place(screen, "Backdrop", 0f, 0f, 1f, 1f), background,
                    new Color(0.39f, 0.36f, 0.33f));
            }

            return screen;
        }

        private MenuChoiceButton Choice(Transform panel, string caption, float bottom, float top, Action clicked)
        {
            RectTransform rect = Place(panel, caption, 0.7f, bottom, 0.93f, top);
            var image = Fill(rect, Ink, true);
            var button = rect.gameObject.AddComponent<MenuChoiceButton>();
            TMP_Text label = Text(rect, caption, 39, Orange, TextAlignmentOptions.Center,
                0.02f, 0f, 0.98f, 1f);
            button.Configure(image, label, Orange, Ink);
            button.onClick.AddListener(() => clicked());
            return button;
        }

        private TMP_Text Text(Transform parent, string value, float size, Color color,
            TextAlignmentOptions alignment, float left, float bottom, float right, float top)
        {
            var label = Place(parent, "Text", left, bottom, right, top).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = _font;
            label.text = value;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        private static void Frame(RectTransform panel, Color color)
        {
            Fill(Place(panel, "Top edge", 0f, 1f, 1f, 1f), color).rectTransform.offsetMin = new Vector2(0f, -2f);
            Fill(Place(panel, "Bottom edge", 0f, 0f, 1f, 0f), color).rectTransform.offsetMax = new Vector2(0f, 2f);
            Fill(Place(panel, "Left edge", 0f, 0f, 0f, 1f), color).rectTransform.offsetMax = new Vector2(2f, 0f);
            Fill(Place(panel, "Right edge", 1f, 0f, 1f, 1f), color).rectTransform.offsetMin = new Vector2(-2f, 0f);
        }

        private static RectTransform Place(
            Transform parent, string name, float left, float bottom, float right, float top)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Image Fill(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private static RawImage Picture(RectTransform rect, Texture texture, Color color)
        {
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
    }
}
