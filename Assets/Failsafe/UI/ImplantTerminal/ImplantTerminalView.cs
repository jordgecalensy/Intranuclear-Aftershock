using Failsafe.Implants;
using Failsafe.UI.MainMenuNew;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.UI.Terminal
{
    public sealed class ImplantTerminalView : MonoBehaviour
    {
        [SerializeField] private ImplantStation _station;
        [SerializeField] private TMP_Text _heading;
        [SerializeField] private TMP_Text _message;
        [SerializeField] private Button _initiate;
        [SerializeField] private Button[] _choices;

        private void Awake()
        {
            Configure(_initiate);
            _initiate.onClick.AddListener(() => _station?.Initiate());
            for (int i = 0; i < _choices.Length; i++)
            {
                int index = i;
                Configure(_choices[i]);
                _choices[i].onClick.AddListener(() => _station?.Select(index));
            }
        }

        private void OnEnable()
        {
            if (_station != null)
                _station.StateChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (_station != null)
                _station.StateChanged -= Refresh;
        }

        private void Configure(Button button)
        {
            if (button is not MenuChoiceButton menu || button.targetGraphic is not Image background)
                return;
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            menu.Configure(background, label, new Color32(221, 104, 21, 255),
                new Color32(13, 11, 9, 255), false);
            menu.SetCaption(label.text);
        }

        private void Refresh()
        {
            bool available = _station != null && !_station.Installed;
            bool choosing = available && _station.Initiated && _station.SelectedPerk == null;
            _initiate.gameObject.SetActive(available && !_station.Initiated);
            for (int i = 0; i < _choices.Length; i++)
            {
                var perk = _station != null ? _station.GetChoice(i) : null;
                _choices[i].gameObject.SetActive(choosing && perk != null);
                if (perk != null)
                    _choices[i].GetComponent<MenuChoiceButton>()?.SetCaption(perk.DisplayName);
            }

            _heading.text = _station == null ? "Нет связи" : _station.Installed
                ? "Имплантация завершена" : choosing ? "Выберите один из имплантов для установки"
                : _station.SelectedPerk != null ? "Имплант выбран" : "Инициировать установку импланта?";
            _message.text = _station == null ? "" : _station.Installed
                ? "Процедура завершена. Повторная установка недоступна."
                : _station.SelectedPerk != null ? "Ложитесь на кровать для проведения имплантации."
                : choosing ? "Можно установить только один имплант. Выбор окончательный."
                : "Медицинская система готова к работе.";
        }
    }
}
