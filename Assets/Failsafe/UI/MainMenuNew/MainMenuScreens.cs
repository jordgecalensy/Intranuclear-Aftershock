using System;
using System.Globalization;
using System.Linq;
using Failsafe.Scripts.SaveSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.UI.MainMenuNew
{
    internal sealed class MainMenuScreens
    {
        private static readonly Color Orange = new Color32(221, 104, 21, 255);
        private static readonly Color Ink = new Color32(13, 11, 9, 255);
        private readonly LoadingPanel _loading;
        private readonly TMP_FontAsset _font;
        private readonly Image _titleDot;
        private readonly AspectRatioFitter _videoAspect;
        private readonly RectTransform _skipHint;
        private readonly RectTransform _modal;
        private readonly TMP_Text _modalTitle;
        private readonly TMP_Text _modalMessage;
        private readonly TMP_InputField _nameInput;
        private readonly MenuChoiceButton _affirmative;
        private readonly MenuChoiceButton _negative;

        public GameObject Title { get; }
        public GameObject Loading => _loading.Root;
        public GameObject Video { get; }
        public RawImage VideoImage { get; }
        public bool ModalVisible => _modal.gameObject.activeSelf;
        public string ProfileName => _nameInput.text;

        public MainMenuScreens(
            Transform canvas,
            TMP_FontAsset font,
            Texture2D background,
            Texture2D titleBackground,
            Texture2D titleScanlines,
            Texture2D logo,
            Texture2D scanlines,
            LoadingTipPool loadingTips,
            Action leaveTitle,
            Action confirm,
            Action cancel)
        {
            _font = font;

            RectTransform title = CreateScreen(canvas, "Press Any Button");
            Title = title.gameObject;
            AddBackdrop(title, titleBackground, background, titleScanlines);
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

            _loading = new LoadingPanel(canvas, font, background, titleBackground, titleScanlines, loadingTips);

            RectTransform video = CreateScreen(canvas, "Prologue");
            video.GetComponent<Image>().color = Color.black;
            Video = video.gameObject;
            RectTransform movie = Place(video, "Video", 0f, 0f, 1f, 1f);
            VideoImage = Picture(movie, null, Color.white);
            _videoAspect = movie.gameObject.AddComponent<AspectRatioFitter>();
            _videoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _skipHint = Place(video, "Skip prologue", 0.77f, 0.04f, 0.97f, 0.095f);
            Fill(_skipHint, new Color32(13, 11, 9, 215));
            Text(_skipHint, "ESC / START   SKIP", 24f, Orange, TextAlignmentOptions.Center,
                0f, 0f, 1f, 1f);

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
            _modalMessage.richText = false;
            _affirmative = Choice(panel, "Yes", 0.25f, 0.375f, confirm);
            _negative = Choice(panel, "No", 0.095f, 0.22f, cancel);
            _nameInput = CreateNameInput(panel);
            _nameInput.onValueChanged.AddListener(value =>
                _affirmative.interactable = !string.IsNullOrWhiteSpace(value));
            _nameInput.onSubmit.AddListener(_ => confirm());
            _nameInput.gameObject.SetActive(false);

            _affirmative.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnDown = _negative, selectOnUp = _negative
            };
            _negative.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnUp = _affirmative, selectOnDown = _affirmative
            };
            _nameInput.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnRight = _affirmative, selectOnDown = _negative
            };
            _modal.gameObject.SetActive(false);
            Video.SetActive(false);
        }

        public static void DecorateMainBackground(RectTransform background, Texture2D scanlines)
        {
            Fill(Place(background, "Right frame accent", 0.978f, 0.027f, 0.989f, 0.117f), Orange);
            if (scanlines != null)
                Picture(Place(background, "Scanlines", 0f, 0f, 1f, 1f), scanlines, Color.white);
        }

        public void ShowLoading() => _loading.Show();

        public void ShowVideo(Texture videoTexture, bool showSkipHint)
        {
            _skipHint.gameObject.SetActive(showSkipHint);
            VideoImage.texture = videoTexture;
            _videoAspect.aspectRatio = (float)videoTexture.width / videoTexture.height;
            Video.SetActive(true);
            Loading.SetActive(false);
        }

        public void ShowModal(string title, string message, string affirmative, string negative, bool nameInput)
        {
            _modalTitle.text = title;
            _modalMessage.text = message;
            _affirmative.SetCaption(affirmative);
            _negative.SetCaption(negative);
            _affirmative.gameObject.SetActive(!string.IsNullOrEmpty(affirmative));
            _nameInput.SetTextWithoutNotify(string.Empty);
            _nameInput.gameObject.SetActive(nameInput);
            _affirmative.interactable = !nameInput;
            _modal.SetAsLastSibling();
            _modal.gameObject.SetActive(true);
            if (nameInput)
            {
                _nameInput.Select();
                _nameInput.ActivateInputField();
            }
            else
            {
                _negative.Select();
            }
        }

        public void HideModal() => _modal.gameObject.SetActive(false);

        public ProfileActions CreateProfileActions(Transform parent, Texture2D scanlines, Texture2D actionFrame,
            Texture2D playIcon, Texture2D createIcon, Texture2D deleteIcon, Action play, Action create, Action delete)
        {
            RectTransform panel = Place(parent, "Profile actions", 0.738f, 0.026f, 0.921f, 0.977f);
            Fill(panel, Ink, true);
            Picture(Place(panel, "Scanlines", 0f, 0f, 1f, 1f), scanlines, new Color(0.22f, 0.20f, 0.18f, 0.55f));
            Frame(panel, Orange);
            Fill(Place(panel, "Divider", 0f, 0.705f, 1f, 0.705f), Orange).rectTransform.sizeDelta = new Vector2(0f, 3f);

            TMP_Text info = Text(panel, string.Empty, 25f, Orange, TextAlignmentOptions.TopLeft,
                0.12f, 0.73f, 0.92f, 0.94f);
            var playButton = ProfileAction(panel, "Play", 0.578f, actionFrame, playIcon, 0.38f, play);
            var createButton = ProfileAction(panel, "Create", 0.369f, actionFrame, createIcon, 0.38f, create);
            var deleteButton = ProfileAction(panel, "Delete", 0.159f, actionFrame, deleteIcon, 0.74f, delete);
            return new ProfileActions(info, playButton, createButton, deleteButton);
        }

        private Button ProfileAction(Transform parent, string caption, float middle,
            Texture2D actionFrame, Texture2D texture, float iconSize, Action action)
        {
            RectTransform actionArea = Place(parent, caption, 0.18f, middle - 0.105f, 0.82f, middle + 0.067f);
            Fill(actionArea, new Color32(0, 0, 0, 1), true);
            RectTransform squareArea = Place(actionArea, "Icon area", 0f, 0.24f, 1f, 1f);
            RectTransform square = Place(squareArea, "Square", 0f, 0f, 1f, 1f);
            var squareAspect = square.gameObject.AddComponent<AspectRatioFitter>();
            squareAspect.aspectRatio = 1f;
            squareAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            Image fill = Fill(square, Color.clear);
            Picture(Place(square, "Frame", 0f, 0f, 1f, 1f), actionFrame, Color.white);
            float margin = (1f - iconSize) * 0.5f;
            RectTransform iconArea = Place(square, "Icon", margin, margin, 1f - margin, 1f - margin);
            RawImage icon = Picture(Place(iconArea, "Image", 0f, 0f, 1f, 1f), texture, Color.white);
            if (texture != null)
            {
                var iconAspect = icon.gameObject.AddComponent<AspectRatioFitter>();
                iconAspect.aspectRatio = (float)texture.width / texture.height;
                iconAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            }

            Text(actionArea, caption, 25f, Orange, TextAlignmentOptions.Center, 0f, 0f, 1f, 0.23f);
            var button = actionArea.gameObject.AddComponent<MenuChoiceButton>();
            button.ConfigureIcon(fill, icon, Orange, Ink);
            button.onClick.AddListener(() => action());
            return button;
        }

        private TMP_InputField CreateNameInput(Transform parent)
        {
            RectTransform root = Place(parent, "Profile name", 0.075f, 0.43f, 0.94f, 0.565f);
            Image background = Fill(root, Ink, true);
            Frame(root, Orange);
            RectTransform viewport = Place(root, "Text viewport", 0.03f, 0.08f, 0.97f, 0.92f);
            viewport.gameObject.AddComponent<RectMask2D>();
            TMP_Text text = Text(viewport, string.Empty, 29f, Orange, TextAlignmentOptions.Left, 0f, 0f, 1f, 1f);
            text.enableAutoSizing = false;
            text.fontSize = 29f;
            text.richText = false;

            var input = root.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = viewport;
            input.textComponent = text;
            input.targetGraphic = background;
            input.transition = Selectable.Transition.None;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = RunProfileStore.MaxNameLength;
            input.richText = false;
            input.customCaretColor = true;
            input.caretColor = Orange;
            return input;
        }

        public void Tick()
        {
            if (Title.activeSelf)
                _titleDot.enabled = Time.unscaledTime % 1f < 0.55f;

            _loading.Tick();
        }

        internal sealed class LoadingPanel
        {
            private static readonly (float Width, float Speed, float Start, bool StartsMovingLeft)[] MarkerLayout =
            {
                (0.006f, 0.19f, 0.038f, false),
                (0.044f, 0.36f, 0.16f, true),
                (0.023f, 0.58f, 0.36f, false)
            };

            private readonly string[] _tips;
            private readonly System.Random _tipRandom = new();
            private readonly float _tipInterval;
            private readonly TMP_Text _tipText;
            private readonly RectTransform[] _markers = new RectTransform[MarkerLayout.Length];
            private int _tipIndex = -1;
            private float _nextTip;
            private float _loadingStarted;
            public GameObject Root { get; }

            public LoadingPanel(Transform canvas, TMP_FontAsset font, Texture2D background,
                Texture2D titleBackground, Texture2D titleScanlines, LoadingTipPool loadingTips)
            {
                _tips = loadingTips != null
                    ? loadingTips.Tips.Where(tip => !string.IsNullOrWhiteSpace(tip)).Select(tip => tip.Trim()).Distinct().ToArray()
                    : Array.Empty<string>();
                _tipInterval = loadingTips != null ? loadingTips.RotationInterval : 5f;

                RectTransform loading = CreateScreen(canvas, "Loading");
                Root = loading.gameObject;
                AddBackdrop(loading, titleBackground, background, titleScanlines);
                Frame(Place(loading, "Loading frame", 0.015f, 0.03f, 0.987f, 0.977f), Orange, 3f);
                _tipText = CreateText(font, loading, string.Empty, 30f, Orange, TextAlignmentOptions.TopLeft,
                    0.04f, 0.75f, 0.35f, 0.91f);
                _tipText.richText = false;
                _tipText.overflowMode = TextOverflowModes.Ellipsis;
                RectTransform track = Place(loading, "Loading track", 0.04f, 0.082f, 0.954f, 0.17f);
                RectTransform lane = Place(track, "Marker lane", 0.003f, 0.052f, 0.997f, 0.948f);
                for (int i = 0; i < _markers.Length; i++)
                {
                    var (width, _, start, _) = MarkerLayout[i];
                    _markers[i] = Place(lane, $"Marker {i + 1}", start, 0f, start + width, 1f);
                    Fill(_markers[i], Orange);
                }
                Frame(track, Orange, 4f);
                Fill(Place(loading, "Right frame accent", 0.978f, 0.082f, 0.987f, 0.17f), Orange);
                Root.SetActive(false);
            }

            public void Show()
            {
                if (Root.activeSelf)
                    return;

                _loadingStarted = Time.unscaledTime;
                MoveMarkers(0f);
                ChangeTip();
                Root.SetActive(true);
            }

            public void Tick()
            {
                if (!Root.activeSelf)
                    return;

                MoveMarkers(Time.unscaledTime - _loadingStarted);
                if (_tips.Length > 1 && Time.unscaledTime >= _nextTip)
                    ChangeTip();
            }

            private void MoveMarkers(float elapsed)
            {
                for (int i = 0; i < _markers.Length; i++)
                {
                    var (width, speed, start, startsMovingLeft) = MarkerLayout[i];
                    float travel = 1f - width;
                    float phase = startsMovingLeft ? 2f * travel - start : start;
                    float x = Mathf.PingPong(phase + elapsed * speed, travel);
                    _markers[i].anchorMin = new Vector2(x, 0f);
                    _markers[i].anchorMax = new Vector2(x + width, 1f);
                }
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
        }

        private static RectTransform CreateScreen(Transform canvas, string name)
        {
            RectTransform screen = Place(canvas, name, 0f, 0f, 1f, 1f);
            Fill(screen, Ink, true);
            return screen;
        }

        private static void AddBackdrop(RectTransform parent, Texture2D background, Texture2D glitch, Texture2D scanlines)
        {
            if (background != null)
                Picture(Place(parent, "Background", 0f, 0f, 1f, 1f), background, Color.white);
            if (glitch != null)
                Picture(Place(parent, "Glitch", 0f, 0f, 1f, 1f), glitch, Color.white);
            if (scanlines != null)
                Picture(Place(parent, "Scanlines", 0f, 0f, 1f, 1f), scanlines, Color.white);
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
            return CreateText(_font, parent, value, size, color, alignment, left, bottom, right, top);
        }

        private static TMP_Text CreateText(TMP_FontAsset font, Transform parent, string value,
            float size, Color color, TextAlignmentOptions alignment, float left, float bottom, float right, float top)
        {
            var label = Place(parent, "Text", left, bottom, right, top).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = value;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        internal static void Frame(RectTransform panel, Color color, float thickness = 2f)
        {
            Fill(Place(panel, "Top edge", 0f, 1f, 1f, 1f), color).rectTransform.offsetMin = new Vector2(0f, -thickness);
            Fill(Place(panel, "Bottom edge", 0f, 0f, 1f, 0f), color).rectTransform.offsetMax = new Vector2(0f, thickness);
            Fill(Place(panel, "Left edge", 0f, 0f, 0f, 1f), color).rectTransform.offsetMax = new Vector2(thickness, 0f);
            Fill(Place(panel, "Right edge", 1f, 0f, 1f, 1f), color).rectTransform.offsetMin = new Vector2(-thickness, 0f);
        }

        internal static RectTransform Place(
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

        internal static Image Fill(RectTransform rect, Color color, bool raycast = false)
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

    internal sealed class ProfileActions
    {
        private readonly TMP_Text _info;
        private readonly Button _play;
        private readonly Button _create;
        private readonly Button _delete;

        public ProfileActions(TMP_Text info, Button play, Button create, Button delete)
        {
            _info = info;
            _play = play;
            _create = create;
            _delete = delete;
        }

        public void FocusCreate() => _create.Select();

        public void ShowProfile(bool hasProfile, RunSaveFile save)
        {
            _play.gameObject.SetActive(hasProfile);
            _delete.gameObject.SetActive(hasProfile);
            _info.text = hasProfile ? FormatProfileInfo(save) : "No profiles";
        }

        private static string FormatProfileInfo(RunSaveFile save)
        {
            const string heading = "///Info about\nprofile";
            RunCheckpointData checkpoint = save?.checkpoint;
            if (checkpoint?.hasCheckpoint != true)
                return $"{heading}\n\nNo saved run";

            string info = $"{heading}\nFloor {(long)checkpoint.floorIndex + 1}";
            if (save.IsEnded)
                info += "\nRun ended";

            long savedAt = checkpoint.createdAtUnixMilliseconds;
            if (savedAt <= 0 || savedAt > 253402300799999L)
                return info;

            DateTimeOffset localTime = DateTimeOffset.FromUnixTimeMilliseconds(savedAt).ToLocalTime();
            return info + "\n" + localTime.ToString("dd'/'MM'/'yyyy\nHH':'mm':'ss", CultureInfo.InvariantCulture);
        }
    }
}
