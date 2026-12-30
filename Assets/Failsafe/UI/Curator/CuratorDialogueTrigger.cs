using Failsafe.Player;
using Failsafe.Player.UI;
using Failsafe.PlayerMovements;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Failsafe.UI.Curator
{
    //[DisallowMultipleComponent]
    public sealed class CuratorDialogueTrigger : MonoBehaviour
    {
        [SerializeField] private DialogueBundle _dialogue;
        [TextArea, SerializeField] private string _placeholder;

        // Resolve the current HUD at the time of the event, including after a train reload.
        public void Play()
        {
            if (!isActiveAndEnabled || _dialogue == null)
                return;

            var scope = LifetimeScope.Find<PlayerLifetimeScope>(gameObject.scene);
            if (scope == null || scope.Container == null)
                return;

            var hud = scope.Container.Resolve<PlayerUIController>();
            if (hud == null || !hud.TryGetComponent(out CuratorDialogueView view))
            {
                Debug.LogWarning("The player HUD is missing the curator dialogue view.", this);
                return;
            }

            view.Show(_dialogue, _placeholder, scope.Container.Resolve<PlayerControlBlocker>());
        }
    }
}
