using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class OnSelectEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private bool _addArrow;
    [SerializeField] private Color _targetColor;
    [SerializeField] private TextMeshProUGUI _mainTextMeshProUGUI;
    [SerializeField] private List<TextMeshProUGUI> _optionalTextsGO;

    private readonly Dictionary<TextMeshProUGUI, Color> _originalTextColors = new();
    private Image _buttonBackground;
    private Button _button;
    private Color _originalBackgroundColor;
    private string _caption;
    private bool _hovered;
    private bool _selected;

    private void Start()
    {
        _buttonBackground = GetComponent<Image>();
        _button = GetComponent<Button>();
        _originalBackgroundColor = _buttonBackground.color;

        foreach (TextMeshProUGUI label in _optionalTextsGO)
        {
            if (label != null)
                _originalTextColors[label] = label.color;
        }
        _originalTextColors[_mainTextMeshProUGUI] = _mainTextMeshProUGUI.color;
        RefreshCaption();
    }

    public void RefreshCaption()
    {
        _caption = _mainTextMeshProUGUI.text;
        ApplyEffect();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
        ApplyEffect();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        ApplyEffect();
    }

    public void OnSelect(BaseEventData eventData)
    {
        _selected = true;
        ApplyEffect();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        _selected = false;
        ApplyEffect();
    }

    private void OnDisable()
    {
        _hovered = false;
        _selected = false;
        ApplyEffect();
    }

    private void ApplyEffect()
    {
        if (_buttonBackground == null)
            return;

        bool highlight = (_hovered || _selected) && (_button == null || _button.IsInteractable());
        foreach (var entry in _originalTextColors)
        {
            Color target = _targetColor;
            target.a = entry.Value.a;
            entry.Key.color = highlight ? target : entry.Value;
        }

        _mainTextMeshProUGUI.text = highlight && _addArrow ? ">" + _caption : _caption;
        _buttonBackground.color = highlight ? Color.white : _originalBackgroundColor;
        if (_button != null && _button.transition == Selectable.Transition.SpriteSwap)
            _buttonBackground.overrideSprite = highlight ? _button.spriteState.highlightedSprite : null;
    }
}
