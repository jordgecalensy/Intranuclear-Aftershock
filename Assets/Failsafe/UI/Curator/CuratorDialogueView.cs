using System.Collections;
using Failsafe.Player.UI;
using Failsafe.PlayerMovements;
using FMODUnity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Failsafe.UI.Curator
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerUIController), typeof(StudioEventEmitter))]
    public sealed class CuratorDialogueView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _speaker;
        [SerializeField] private Image _portrait;
        [SerializeField] private TMP_Text _preview;
        [SerializeField] private GameObject _previewPanel;
        [SerializeField, Min(1f)] private float _previewSeconds = 5f;

        private PlayerUIController _hud;
        private StudioEventEmitter _emitter;

        private void Awake()
        {
            _hud = GetComponent<PlayerUIController>();
            _emitter = GetComponent<StudioEventEmitter>();
            _speaker.outlineWidth = 0.18f;
            _previewPanel.SetActive(false);
        }

        public void Show(DialogueBundle dialogue, string placeholder, PlayerControlBlocker controls)
        {
            if (isActiveAndEnabled && dialogue != null)
                StartCoroutine(ShowWhenReady(dialogue, placeholder, controls));
        }

        private IEnumerator ShowWhenReady(DialogueBundle dialogue, string placeholder, PlayerControlBlocker controls)
        {
            // The implant is applied under a black screen. Wait until the HUD is visible.
            while (Time.timeScale <= 0f || _emitter.IsPlaying() || !string.IsNullOrEmpty(_speaker.text) ||
                   (controls != null && controls.IsLockedBy(PlayerControlLockIds.Implantation)))
                yield return null;

            if (TryPlayVoice(dialogue) || string.IsNullOrWhiteSpace(placeholder))
                yield break;

            _speaker.text = dialogue.Curator.ToString().Replace('_', ' ');
            _portrait.sprite = Resources.Load<Sprite>($"Curators/{dialogue.Curator}/{dialogue.Emotion}");
            _portrait.color = Color.white;
            _preview.text = placeholder;
            _previewPanel.SetActive(true);
            yield return new WaitForSeconds(_previewSeconds);
            ClearPreview();
        }

        private bool TryPlayVoice(DialogueBundle dialogue)
        {
            if (dialogue.VoiceLine.IsNull)
                return false;

            try
            {
                // Refresh FMOD's cached event description before the HUD reads its duration.
                _emitter.ChangeEvent(dialogue.VoiceLine);
                _hud.ShowDialogueUI(dialogue);
                return true;
            }
            catch (EventNotFoundException exception)
            {
                Debug.LogWarning(exception.Message, this);
                return false;
            }
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (_previewPanel.activeSelf)
                ClearPreview();
        }

        private void ClearPreview()
        {
            _previewPanel.SetActive(false);
            _preview.text = string.Empty;
            _speaker.text = string.Empty;
            _portrait.sprite = null;
            _portrait.color = Color.clear;
        }
    }
}
