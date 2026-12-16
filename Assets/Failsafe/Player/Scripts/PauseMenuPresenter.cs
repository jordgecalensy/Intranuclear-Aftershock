using System;
using Cysharp.Threading.Tasks;
using Failsafe.Inventory.Integration;
using Failsafe.PlayerMovements;
using Failsafe.Scripts.Health;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.MainMenuNew;
using FMODUnity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace Failsafe.Player.Scripts
{
    internal sealed class PauseMenuPresenter : ITickable, IDisposable
    {
        private static readonly Color Orange = new Color32(221, 104, 21, 255);
        private static readonly Color Ink = new Color32(13, 11, 9, 255);

        private readonly Transform _playerRoot;
        private readonly TMP_FontAsset _font;
        private readonly IHealth _health;
        private readonly InputHandler _input;
        private readonly PlayerControlBlocker _controls;
        private readonly CursorLock _cursor;
        private readonly RunAutosaveController _autosave;
        private readonly IRunSessionCoordinator _runs;
        private readonly InventoryInputController3D _inventory;
        private readonly InventoryItemContextMenuController3D _inventoryContext;
        private readonly InventoryDragController3D _inventoryDrag;

        private GameObject _view;
        private GameObject _ownedEventSystem;
        private GameObject _previousSelection;
        private Button _mainMenuButton;
        private Button _quitButton;
        private TMP_Text _status;
        private float _previousTimeScale;
        private bool _previousCursorLock;
        private bool _previousInputEnabled;
        private bool _previousAudioPaused;
        private FMOD.Studio.Bus _masterBus;
        private bool _previousBusPaused;
        private bool _restoreBusPause;
        private bool _paused;
        private bool _leaving;
        private bool _disposed;

        public PauseMenuPresenter(Transform playerRoot, TMP_FontAsset font, IHealth health,
            InputHandler input, PlayerControlBlocker controls, CursorLock cursor,
            RunAutosaveController autosave, IRunSessionCoordinator runs)
        {
            _playerRoot = playerRoot;
            _font = font;
            _health = health;
            _input = input;
            _controls = controls;
            _cursor = cursor;
            _autosave = autosave;
            _runs = runs;
            _inventory = playerRoot.GetComponentInChildren<InventoryInputController3D>(true);
            _inventoryContext = playerRoot.GetComponentInChildren<InventoryItemContextMenuController3D>(true);
            _inventoryDrag = playerRoot.GetComponentInChildren<InventoryDragController3D>(true);
        }

        public void Tick()
        {
            if (_disposed || _leaving)
                return;

            if (_health.IsDead)
            {
                ClosePause(resumeGameplay: false);
                return;
            }

            if (Keyboard.current?.escapeKey.wasPressedThisFrame != true)
                return;

            if (_paused)
            {
                ClosePause(resumeGameplay: true);
                return;
            }

            if (!_runs.IsBusy && !_controls.IsLockedBy(PlayerControlLockIds.Cutscene) &&
                !_controls.IsLockedBy(PlayerControlLockIds.Implantation) &&
                !_controls.IsLockedBy(PlayerControlLockIds.TrainRide) && !HandleInventoryEscape())
                OpenPause();
        }

        private bool HandleInventoryEscape()
        {
            // Focused interactions handle Escape in their own Update.
            if (_controls.IsLockedBy(PlayerControlLockIds.ChestOpened) ||
                _controls.IsLockedBy(PlayerControlLockIds.TerminalOpened))
                return true;

            if (_inventory == null || (!_inventory.IsOpen && !_inventory.IsTransitioning))
                return false;

            if (!_inventory.IsTransitioning && _inventoryContext?.IsModalOpen != true && _inventoryDrag?.IsDragging != true)
                _inventory.Close();

            return true;
        }

        private void OpenPause()
        {
            EnsureEventSystem();
            if (_view == null)
                CreateView();

            _previousSelection = EventSystem.current?.currentSelectedGameObject;
            _previousTimeScale = Time.timeScale;
            _previousCursorLock = _cursor.IsCursorLocked;
            _previousInputEnabled = _input.IsGameplayInputEnabled;
            _previousAudioPaused = AudioListener.pause;
            _paused = true;

            _controls.AddLock(PlayerControlLockIds.PauseMenu, PlayerControlBlock.All);
            _input.SetGameplayInputEnabled(false);
            _cursor.SetCursorLocked(false);
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (RuntimeManager.IsInitialized &&
                RuntimeManager.StudioSystem.getBus("bus:/", out _masterBus) == FMOD.RESULT.OK &&
                _masterBus.getPaused(out _previousBusPaused) == FMOD.RESULT.OK)
            {
                _restoreBusPause = _masterBus.setPaused(true) == FMOD.RESULT.OK;
            }

            SetButtonsEnabled(true);
            _status.text = string.Empty;
            _view.SetActive(true);
            _mainMenuButton.Select();
        }

        private void ClosePause(bool resumeGameplay)
        {
            if (!_paused)
                return;

            _paused = false;
            Time.timeScale = _previousTimeScale;
            AudioListener.pause = _previousAudioPaused;
            if (_restoreBusPause && _masterBus.isValid())
                _masterBus.setPaused(_previousBusPaused);
            _restoreBusPause = false;
            _controls.RemoveLock(PlayerControlLockIds.PauseMenu);

            if (_view != null)
                _view.SetActive(false);

            if (resumeGameplay)
            {
                _input.SetGameplayInputEnabled(_previousInputEnabled);
                _cursor.SetCursorLocked(_previousCursorLock);
                GameObject selection = _previousSelection != null && _previousSelection.activeInHierarchy
                    ? _previousSelection : null;
                EventSystem.current?.SetSelectedGameObject(selection);
            }

            if (_ownedEventSystem != null)
                _ownedEventSystem.SetActive(false);
        }

        private bool TryStartExit(bool quittingApplication)
        {
            if (!_paused || _leaving || _runs.IsBusy)
                return false;

            _leaving = true;
            SetButtonsEnabled(false);
            try
            {
                _autosave.SaveBeforeExit(quittingApplication);
            }
            catch (Exception exception)
            {
                RunSaveLog.Error(RunSaveLog.Autosave, $"Exit checkpoint failed: {exception.Message}");
            }

            return true;
        }

        private async UniTask ReturnToMenuAsync()
        {
            if (!TryStartExit(quittingApplication: false))
                return;

            _status.text = "Загрузка главного меню…";
            try
            {
                global::MainMenu.SkipTitleOnReturn();
                RunSaveOperationResult result = await _runs.ReturnToMainMenuAsync();
                if (result.Succeeded)
                    ClosePause(resumeGameplay: false);
                else
                    ShowLoadError(result.Error);
            }
            catch (Exception exception)
            {
                ShowLoadError(exception.Message);
            }
        }

        private void QuitGame()
        {
            if (TryStartExit(quittingApplication: true))
                global::MainMenu.QuitApplication();
        }

        private void ShowLoadError(string error)
        {
            RunSaveLog.Error(RunSaveLog.Menu, $"Failed to return to the main menu: {error}");
            if (_disposed)
                return;

            _leaving = false;
            _status.text = "Не удалось открыть главное меню.";
            SetButtonsEnabled(true);
            _mainMenuButton.Select();
        }

        private void SetButtonsEnabled(bool enabled)
        {
            _mainMenuButton.interactable = enabled;
            _quitButton.interactable = enabled;
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null)
                return;

            if (_ownedEventSystem == null)
            {
                _ownedEventSystem = new GameObject("Pause Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                SceneManager.MoveGameObjectToScene(_ownedEventSystem, _playerRoot.gameObject.scene);
            }
            else
            {
                _ownedEventSystem.SetActive(true);
            }
        }

        private void CreateView()
        {
            _view = new GameObject("Pause Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(_view, _playerRoot.gameObject.scene);
            _view.layer = LayerMask.NameToLayer("UI");
            var canvas = _view.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1500;
            var scaler = _view.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Transform root = _view.transform;
            MainMenuScreens.Fill(MainMenuScreens.Place(root, "Backdrop", 0f, 0f, 1f, 1f), new Color32(0, 0, 0, 170), true);
            RectTransform panel = MainMenuScreens.Place(root, "Panel", 0.34f, 0.32f, 0.66f, 0.68f);
            MainMenuScreens.Fill(panel, Ink);
            MainMenuScreens.Frame(panel, Orange, 3f);
            RectTransform header = MainMenuScreens.Place(panel, "Header", 0f, 0.76f, 1f, 1f);
            MainMenuScreens.Fill(header, Orange);
            MakeText(header, "ПАУЗА", 48f, Ink, 0.08f, 0f, 0.92f, 1f);
            _mainMenuButton = MakeButton(panel, "В главное меню", 0.50f, 0.68f, () => ReturnToMenuAsync().Forget());
            _quitButton = MakeButton(panel, "Выйти из игры", 0.28f, 0.46f, QuitGame);
            _mainMenuButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = _quitButton };
            _quitButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _mainMenuButton };
            _status = MakeText(panel, string.Empty, 26f, Orange, 0.08f, 0.04f, 0.92f, 0.24f);
        }

        private Button MakeButton(Transform parent, string caption, float bottom, float top, Action clicked)
        {
            RectTransform buttonRect = MainMenuScreens.Place(parent, caption, 0.08f, bottom, 0.92f, top);
            MainMenuScreens.Fill(buttonRect, new Color32(0, 0, 0, 1), true);
            Image fill = MainMenuScreens.Fill(MainMenuScreens.Place(buttonRect, "Fill", 0f, 0f, 1f, 1f), Color.clear);
            MainMenuScreens.Frame(buttonRect, Orange, 3f);
            TMP_Text label = MakeText(buttonRect, caption, 32f, Orange, 0.06f, 0f, 0.94f, 1f);
            var button = buttonRect.gameObject.AddComponent<MenuChoiceButton>();
            button.Configure(fill, label, Orange, Ink, highlightPointerSelection: false);
            button.SetCaption(caption);
            button.onClick.AddListener(() => clicked());
            return button;
        }

        private TMP_Text MakeText(Transform parent, string caption, float size, Color color,
            float left, float bottom, float right, float top)
        {
            var label = MainMenuScreens.Place(parent, "Text", left, bottom, right, top).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null)
                label.font = _font;
            label.text = caption;
            label.color = color;
            label.alignment = TextAlignmentOptions.Left;
            label.raycastTarget = false;
            label.richText = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16f;
            label.fontSizeMax = size;
            return label;
        }

        public void Dispose()
        {
            _disposed = true;
            ClosePause(resumeGameplay: false);
            if (_view != null)
                Object.Destroy(_view);
            if (_ownedEventSystem != null)
                Object.Destroy(_ownedEventSystem);
        }
    }
}
