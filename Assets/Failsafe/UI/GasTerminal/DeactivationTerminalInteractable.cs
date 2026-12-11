using Failsafe.Scripts.World;
using UnityEngine;

namespace Failsafe.UI.Terminal
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ObjectDeactivator))]
    public sealed class DeactivationTerminalInteractable : Interactable
    {
        [SerializeField] private DeactivationTerminalView _view;

        private void Awake()
        {
            if (_view != null)
                _view.Bind(GetComponent<ObjectDeactivator>());
        }

        protected override void Interact(PlayerInteractionContext context)
        {
            if (!isActiveAndEnabled || _view == null)
                return;

            Canvas canvas = _view.GetComponent<Canvas>();
            if (canvas != null && context?.PlayerCamera != null)
                canvas.worldCamera = context.PlayerCamera;

            _view.Open();
        }
    }
}
