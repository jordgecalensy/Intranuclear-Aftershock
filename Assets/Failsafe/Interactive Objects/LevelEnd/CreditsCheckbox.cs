using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Failsafe.LevelEnd
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnityEngine.UI.Button))]
    public sealed class CreditsCheckbox : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IPointerUpHandler,
        ISelectHandler,
        IDeselectHandler
    {
        public static readonly Color DefaultCheckedColor = new Color32(255, 91, 0, 255);
        public static readonly Color DefaultHoverColor = new Color32(255, 91, 0, 72);
        public static readonly Color DefaultPressedColor = new Color32(255, 91, 0, 145);
        public static readonly Color DefaultUncheckedColor = new Color32(255, 91, 0, 0);

        [SerializeField] private UnityEngine.UI.Image _checkmarkImage;
        [SerializeField] private Color _checkedColor = DefaultCheckedColor;
        [SerializeField] private Color _hoverPreviewColor = DefaultHoverColor;
        [SerializeField] private Color _pressedPreviewColor = DefaultPressedColor;
        [SerializeField] private Color _uncheckedColor = DefaultUncheckedColor;

        private UnityEngine.UI.Button _button;
        private bool _isHovered;
        private bool _isPressed;
        private bool _isSelected;
        private bool _selectedByPointer;
        private bool _listenerBound;

        public bool IsChecked { get; private set; }
        public UnityEngine.UI.Button Button => _button != null ? _button : GetComponent<UnityEngine.UI.Button>();
        public UnityEngine.UI.Image CheckmarkImage => _checkmarkImage;

        public event Action<CreditsCheckbox, bool> StateChanged;

        private void Awake()
        {
            BindButton();
            UpdateVisual();
        }

        private void OnEnable()
        {
            BindButton();
            UpdateVisual();
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isPressed = false;
            _isSelected = false;
            _selectedByPointer = false;
            UpdateVisual();
        }

        private void OnDestroy()
        {
            if (_button != null && _listenerBound)
            {
                _button.onClick.RemoveListener(Toggle);
                _listenerBound = false;
            }
        }

        public void Configure(UnityEngine.UI.Image checkmarkImage)
        {
            _checkmarkImage = checkmarkImage;
            BindButton();
            UpdateVisual();
        }

        public void Toggle()
        {
            if (_button != null && !_button.interactable)
                return;

            SetChecked(!IsChecked, notify: true);
        }

        public void SetChecked(bool value, bool notify = true)
        {
            if (IsChecked == value)
            {
                UpdateVisual();
                return;
            }

            IsChecked = value;
            UpdateVisual();

            if (notify)
                StateChanged?.Invoke(this, IsChecked);
        }

        public void SetInteractable(bool interactable)
        {
            BindButton();
            if (_button != null)
                _button.interactable = interactable;

            if (!interactable)
            {
                _isHovered = false;
                _isPressed = false;
                _isSelected = false;
                _selectedByPointer = false;
            }

            UpdateVisual();
        }

        public void ResetState()
        {
            BindButton();
            IsChecked = false;
            _isHovered = false;
            _isPressed = false;
            _isSelected = false;
            _selectedByPointer = false;
            UpdateVisual();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            UpdateVisual();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
            UpdateVisual();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
                return;

            if (_button != null && !_button.interactable)
                return;

            _isPressed = true;
            _selectedByPointer = true;
            UpdateVisual();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
            UpdateVisual();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _isSelected = true;
            UpdateVisual();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            _selectedByPointer = false;
            UpdateVisual();
        }

        private void BindButton()
        {
            if (_button == null)
                _button = GetComponent<UnityEngine.UI.Button>();

            if (_button == null)
                return;

            _button.transition = UnityEngine.UI.Selectable.Transition.None;
            if (!_listenerBound)
            {
                _button.onClick.AddListener(Toggle);
                _listenerBound = true;
            }
        }

        private void UpdateVisual()
        {
            if (_checkmarkImage == null)
                return;

            if (IsChecked)
            {
                _checkmarkImage.color = _checkedColor;
                return;
            }

            if (_button != null && !_button.interactable)
            {
                _checkmarkImage.color = _uncheckedColor;
                return;
            }

            if (_isPressed)
            {
                _checkmarkImage.color = _pressedPreviewColor;
                return;
            }

            bool highlighted = _isHovered || (_isSelected && !_selectedByPointer);
            _checkmarkImage.color = highlighted ? _hoverPreviewColor : _uncheckedColor;
        }
    }
}
