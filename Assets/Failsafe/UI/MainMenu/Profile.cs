using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class Profile : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{

    ProfileMenu _profileMenu;

    [SerializeField] TMP_Text _indexText;
    [SerializeField] TMP_Text _profileNameText;
    [SerializeField] GameObject _selectedFrame;

    private Graphic _managedFill;
    private Color _indexColor;
    private Color _nameColor;
    private bool _chosen;
    private bool _hovered;
    private bool _focused;



    private void Awake()
    {
        _profileMenu = GetComponentInParent<ProfileMenu>();

    }

    public void SetData(int index)
    {
        SetData(index, "PROFILE");
    }

    public void SetData(int index, string profileName)
    {
        _indexText.text = index.ToString("00");
        if (_profileNameText != null)
            _profileNameText.text = profileName;
    }

    public void ConfigureManagedAppearance()
    {
        Button button = GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        var oldEffect = GetComponentInChildren<OnSelectEffect>();
        if (oldEffect != null)
            oldEffect.enabled = false;
        var drag = GetComponentInChildren<DraggableUI>();
        if (drag != null)
            drag.enabled = false;

        _managedFill = button.targetGraphic;
        _indexColor = _indexText.color;
        _nameColor = _profileNameText.color;
        RectTransform label = _profileNameText.rectTransform;
        label.anchorMin = new Vector2(0.32f, 0.5f);
        label.anchorMax = new Vector2(0.94f, 0.5f);
        label.anchoredPosition = Vector2.zero;
        label.sizeDelta = new Vector2(0f, label.sizeDelta.y);
        _profileNameText.fontSize = 25f;
        _profileNameText.alignment = TextAlignmentOptions.MidlineLeft;
        _profileNameText.textWrappingMode = TextWrappingModes.NoWrap;
        _profileNameText.overflowMode = TextOverflowModes.Ellipsis;
        _profileNameText.richText = false;
        _profileNameText.parseCtrlCharacters = false;
        UpdateManagedAppearance();
    }
    public void OnProfileClicked()
    {
        _profileMenu.ProfileClickAction(this);
    }

    public void ShowSelectedProfile()
    {
        SetChosen(true);
    }

    public void DeselectProfile()
    {
        SetChosen(false);
    }

    private void SetChosen(bool chosen)
    {
        _chosen = chosen;
        if (_managedFill == null)
            _selectedFrame.SetActive(chosen);
        else
            UpdateManagedAppearance();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
        UpdateManagedAppearance();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        UpdateManagedAppearance();
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (_managedFill == null)
            return;

        _focused = true;
        UpdateManagedAppearance();
        _profileMenu.RevealProfile(this);
    }

    public void OnDeselect(BaseEventData eventData)
    {
        _focused = false;
        UpdateManagedAppearance();
    }

    private void OnDisable()
    {
        _hovered = false;
        _focused = false;
        UpdateManagedAppearance();
    }

    private void UpdateManagedAppearance()
    {
        if (_managedFill == null)
            return;

        _managedFill.color = _chosen ? Color.white : Color.clear;
        _indexText.color = _chosen ? Color.black : _indexColor;
        _profileNameText.color = _chosen ? Color.black : _nameColor;
        _selectedFrame.SetActive(!_chosen && (_hovered || _focused));
    }
}
