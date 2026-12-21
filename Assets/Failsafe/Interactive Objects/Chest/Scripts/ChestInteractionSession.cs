using Failsafe.Player.View;
using Failsafe.PlayerMovements;

namespace Failsafe.Chests
{
    public sealed class ChestInteractionSession : PlayerFocusSession
    {
        public ChestInteractionSession(
            PlayerControlBlocker controlBlocker,
            PlayerCameraPoseOverride cameraPoseOverride,
            CursorLock cursorLock)
            : base(controlBlocker, cameraPoseOverride, cursorLock, PlayerControlLockIds.ChestOpened)
        {
        }
    }
}
