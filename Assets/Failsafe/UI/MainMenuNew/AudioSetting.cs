using System;
using Failsafe.Music;
using Failsafe.UI.MainMenuNew;
using FMODUnity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AudioSetting : MonoBehaviour
{
    private const float RowSpacing = 0.082f;
    private static readonly Color Ink = new Color32(13, 11, 9, 255);

    [SerializeField] private Slider volumeSlider;
    [SerializeField] private TextMeshProUGUI volumeText;
    [SerializeField] private Button backButton;

    private Slider _musicSlider;
    private TMP_Text _masterPercent;
    private TMP_Text _musicPercent;
    private FMODRuntimeManagerOnGUIHelper _hiddenOverlay;

    private void Awake()
    {
        _musicSlider = Instantiate(volumeSlider, transform);
        _musicSlider.name = "Music Volume Slider";
        TextMeshProUGUI musicText = Instantiate(volumeText, transform);
        musicText.name = "Music Volume Label";
        MoveToSecondRow((RectTransform)_musicSlider.transform);
        MoveToSecondRow(musicText.rectTransform);

        _masterPercent = Bind(volumeSlider, volumeText, "Master volume", GameAudioSettings.PreviewMasterVolume);
        _musicPercent = Bind(_musicSlider, musicText, "Music volume", GameAudioSettings.PreviewMusicVolume);

        AddSectionLabel("Graphics", 0.716f);
        AddSectionLabel("Control", 0.531f);
        AddSectionLabel("Gameplay", 0.439f);
        StyleBackButton();
        Button reset = AddAction("Default", 0.133f, 0.190f, ResetVolume);
        Button save = AddAction("Save", 0.055f, 0.112f, GameAudioSettings.SaveVolume);

        backButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = volumeSlider };
        volumeSlider.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit, selectOnUp = backButton, selectOnDown = _musicSlider
        };
        _musicSlider.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit, selectOnUp = volumeSlider, selectOnDown = reset
        };
        reset.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit, selectOnUp = _musicSlider, selectOnDown = save
        };
        save.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = reset };
    }

    private void OnEnable()
    {
        volumeSlider.SetValueWithoutNotify(GameAudioSettings.MasterVolume);
        _musicSlider.SetValueWithoutNotify(GameAudioSettings.MusicVolume);
        UpdatePercent(_masterPercent, volumeSlider.value);
        UpdatePercent(_musicPercent, _musicSlider.value);

        var overlay = FindFirstObjectByType<FMODRuntimeManagerOnGUIHelper>();
        if (overlay != null && overlay.enabled)
        {
            _hiddenOverlay = overlay;
            overlay.enabled = false;
        }
    }

    private void OnDisable()
    {
        GameAudioSettings.DiscardVolumePreview();
        if (_hiddenOverlay != null)
            _hiddenOverlay.enabled = true;
        _hiddenOverlay = null;
    }

    private static void MoveToSecondRow(RectTransform rect)
    {
        var offset = new Vector2(0f, RowSpacing);
        rect.anchorMin -= offset;
        rect.anchorMax -= offset;
    }

    private TMP_Text Bind(Slider slider, TextMeshProUGUI caption, string title, Action<float> preview)
    {
        caption.text = title;
        RectTransform row = caption.rectTransform;
        TMP_Text percent = CreateLabel(transform, string.Empty, 19f,
            new Vector2(0.671f, row.anchorMin.y), new Vector2(0.732f, row.anchorMax.y));
        percent.name = $"{title} percentage";

        RectTransform track = MainMenuScreens.Place(slider.transform, "Track", 0f, 0.25f, 1f, 0.75f);
        track.SetSiblingIndex(1);
        MainMenuScreens.Frame(track, caption.color, 3f);

        slider.onValueChanged.AddListener(value =>
        {
            UpdatePercent(percent, value);
            preview(value);
        });
        return percent;
    }

    private void AddSectionLabel(string caption, float center)
    {
        TMP_Text label = CreateLabel(transform, caption, 37f,
            new Vector2(0.055f, center - 0.029f), new Vector2(0.318f, center + 0.029f));
        label.color = new Color32(172, 81, 19, 255);
    }

    private void StyleBackButton()
    {
        var rect = (RectTransform)backButton.transform;
        MainMenuScreens.Frame(rect, volumeText.color, 5f);
        TMP_Text arrow = CreateLabel(rect, "<", 113f, Vector2.zero, Vector2.one);
        arrow.alignment = TextAlignmentOptions.Center;
        arrow.fontStyle = FontStyles.Bold;
        backButton.targetGraphic = arrow;
    }

    private Button AddAction(string caption, float bottom, float top, Action onClick)
    {
        RectTransform rect = MainMenuScreens.Place(transform, caption, 0.832f, bottom, 0.948f, top);
        MainMenuScreens.Fill(rect, new Color32(0, 0, 0, 1), true);
        Image background = MainMenuScreens.Fill(MainMenuScreens.Place(rect, "Fill", 0f, 0f, 1f, 1f), Color.clear);
        MainMenuScreens.Frame(rect, volumeText.color, 4f);
        TMP_Text label = CreateLabel(rect, caption, 37f, Vector2.zero, Vector2.one);
        label.alignment = TextAlignmentOptions.Center;
        var button = rect.gameObject.AddComponent<MenuChoiceButton>();
        button.Configure(background, label, volumeText.color, Ink, highlightPointerSelection: false);
        button.SetCaption(caption);
        button.onClick.AddListener(() => onClick());
        return button;
    }

    private TMP_Text CreateLabel(Transform parent, string caption, float size, Vector2 min, Vector2 max)
    {
        TextMeshProUGUI label = Instantiate(volumeText, parent, false);
        label.name = caption;
        label.text = caption;
        label.fontSize = size;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return label;
    }

    private void ResetVolume()
    {
        volumeSlider.value = GameAudioSettings.DefaultVolume;
        _musicSlider.value = GameAudioSettings.DefaultVolume;
    }

    private static void UpdatePercent(TMP_Text label, float value) =>
        label.text = $"{Mathf.RoundToInt(value * 100)}%";
}
