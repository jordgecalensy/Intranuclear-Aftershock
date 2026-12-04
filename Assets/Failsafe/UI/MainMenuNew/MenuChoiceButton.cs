using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.UI.MainMenuNew
{
    internal sealed class MenuChoiceButton : Button
    {
        private TMP_Text _label;
        private string _caption;
        private Color _accent;
        private Color _ink;

        public void Configure(Image background, TMP_Text label, Color accent, Color ink)
        {
            transition = Transition.None;
            targetGraphic = background;
            _label = label;
            _accent = accent;
            _ink = ink;
        }

        public void SetCaption(string caption)
        {
            _caption = caption;
            DoStateTransition(currentSelectionState, true);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (_label == null)
                return;

            bool highlighted = state == SelectionState.Highlighted ||
                state == SelectionState.Selected || state == SelectionState.Pressed;
            targetGraphic.color = highlighted ? _accent : Color.clear;
            _label.color = highlighted ? _ink : _accent;
            _label.text = highlighted ? ">" + _caption : _caption;
        }
    }
}
