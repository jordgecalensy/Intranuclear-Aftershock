using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Failsafe.UI.MainMenuNew
{
    internal sealed class MenuChoiceButton : Button
    {
        private TMP_Text _label;
        private Graphic _icon;
        private string _caption;
        private Color _accent;
        private Color _ink;
        private bool _highlightPointerSelection = true;
        private bool _pointerSelected;
        private bool _pointerOver;

        public void Configure(Image background, TMP_Text label, Color accent, Color ink,
            bool highlightPointerSelection = true)
        {
            transition = Transition.None;
            targetGraphic = background;
            _label = label;
            _accent = accent;
            _ink = ink;
            _highlightPointerSelection = highlightPointerSelection;
        }

        public void SetCaption(string caption)
        {
            _caption = caption;
            DoStateTransition(currentSelectionState, true);
        }

        public void ConfigureIcon(Image background, Graphic icon, Color accent, Color ink)
        {
            transition = Transition.None;
            targetGraphic = background;
            _icon = icon;
            _accent = accent;
            _ink = ink;
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            _pointerOver = true;
            base.OnPointerEnter(eventData);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            _pointerOver = false;
            base.OnPointerExit(eventData);
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            if (!_highlightPointerSelection && eventData.button == PointerEventData.InputButton.Left && IsInteractable())
                _pointerSelected = true;

            base.OnPointerDown(eventData);
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            _pointerSelected = false;
            base.OnDeselect(eventData);
        }

        protected override void OnDisable()
        {
            _pointerOver = false;
            _pointerSelected = false;
            base.OnDisable();
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (_label == null && _icon == null)
                return;

            bool highlighted = state is SelectionState.Highlighted or SelectionState.Pressed ||
                (state == SelectionState.Selected && (!_pointerSelected || _pointerOver));
            targetGraphic.color = highlighted ? _accent : Color.clear;
            if (_icon != null)
            {
                _icon.color = state == SelectionState.Disabled
                    ? new Color(1f, 1f, 1f, 0.35f)
                    : highlighted ? _ink : Color.white;
                return;
            }

            _label.color = highlighted ? _ink : _accent;
            _label.text = highlighted ? ">" + _caption : _caption;
        }
    }
}
