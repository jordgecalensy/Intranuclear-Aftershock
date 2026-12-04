using System;
using Failsafe.Music;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AudioSetting : MonoBehaviour
{
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private TextMeshProUGUI volumeText;

    private void Awake()
    {
        Slider musicSlider = Instantiate(volumeSlider, transform);
        musicSlider.name = "Music Volume Slider";
        TextMeshProUGUI musicText = Instantiate(volumeText, transform);

        PositionRow(volumeSlider, volumeText, 105f);
        PositionRow(musicSlider, musicText, 5f);
        Bind(volumeSlider, volumeText, "Master Volume", GameAudioSettings.MasterVolume,
            GameAudioSettings.SetMasterVolume);
        Bind(musicSlider, musicText, "Music Volume", GameAudioSettings.MusicVolume,
            GameAudioSettings.SetMusicVolume);

        Navigation masterNav = volumeSlider.navigation;
        masterNav.mode = Navigation.Mode.Explicit;
        masterNav.selectOnDown = musicSlider;
        masterNav.selectOnLeft = null;
        masterNav.selectOnRight = null;
        volumeSlider.navigation = masterNav;

        Navigation musicNav = masterNav;
        musicNav.selectOnUp = volumeSlider;
        musicNav.selectOnDown = null;
        musicSlider.navigation = musicNav;
    }

    private void OnDisable() => PlayerPrefs.Save();

    private static void PositionRow(Slider slider, TMP_Text label, float y)
    {
        var sliderRect = (RectTransform)slider.transform;
        sliderRect.anchoredPosition = new Vector2(120f, y);
        sliderRect.sizeDelta = new Vector2(520f, 30f);
        label.rectTransform.anchoredPosition = new Vector2(120f, y + 31f);
        label.rectTransform.sizeDelta = new Vector2(520f, 42f);
        label.alignment = TextAlignmentOptions.Left;
        label.raycastTarget = false;
    }

    private static void Bind(Slider slider, TMP_Text label, string title, float initial, Action<float> setter)
    {
        slider.SetValueWithoutNotify(initial);
        UpdateLabel(label, title, initial);
        slider.onValueChanged.AddListener(value =>
        {
            UpdateLabel(label, title, value);
            setter(value);
        });
    }

    private static void UpdateLabel(TMP_Text label, string title, float value)
    {
        label.text = $"{title}  {Mathf.RoundToInt(value * 100)}%";
    }
}
