using System;
using System.IO;
using Cysharp.Threading.Tasks;
using Failsafe.Music;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.MainMenuNew;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;
using UnityEngine.Video;
using VContainer;

public class MainMenu : MonoBehaviour
{
    private const string PrologueProgressKey = "PrologueProgress";
    private const string BeforeSelectionFile = "BeforeSelection.mp4";
    private const string AfterSelectionFile = "AfterSelection.mp4";
    private const float VideoStartupTimeout = 20f;

    private enum Screen { Title, Main, Profiles, Settings, Loading, Prologue, Selection }
    private enum PrologueProgress { Unseen, SelectionReached, Completed }

    [SerializeField] private Canvas _canvas;
    [SerializeField] private GameObject _mainRoot;
    [SerializeField] private GameObject _settingsRoot;
    [SerializeField] private Button _startButton;
    [SerializeField] private Button _continueButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private Button _exitButton;
    [SerializeField] private Slider _masterSlider;
    [SerializeField] private ProfileMenu _profilePrefab;
    [SerializeField] private EngineerSelectionView _engineerSelection;
    [SerializeField] private TMP_FontAsset _font;
    [SerializeField] private Texture2D _backdrop;
    [SerializeField] private Texture2D _titleBackground;
    [SerializeField] private Texture2D _titleScanlines;
    [SerializeField] private Texture2D _logo;
    [SerializeField] private Texture2D _scanlines;

    [SerializeField, Min(0.5f)] private float _tipInterval = 5f;
    [SerializeField, TextArea] private string[] _loadingTips =
    {
        "Put frequently used items in quick slots.",
        "Keep some stamina in reserve before going into a fight.",
        "Check each operator's perks and equipment before you choose.",
        "Pay attention to sounds when moving through unfamiliar rooms.",
        "Look through containers for supplies."
    };

    private static bool _titleDismissed;
    private IRunSessionCoordinator _runs;
    private IRunSaveRepository _repository;
    private RunProfileStore _profiles;
    private MainMenuScreens _screens;
    private ProfileMenu _profileView;
    private Button _profilesButton;
    private TMP_Text _profileButtonText;
    private CanvasGroup _mainButtons;
    private MusicZoneManager _music;
    private VideoPlayer _video;
    private IDisposable _titleInput;
    private Action _confirm;
    private Action _cancel;
    private GameObject _modalPreviousFocus;
    private Screen _current;
    private bool _playingEnding;
    private bool _waitingForVideo;
    private bool _preloadStarted;
    private int _titleDismissedFrame = -1;
    private float _videoDeadline;

    private PrologueProgress Progress =>
        (PrologueProgress)PlayerPrefs.GetInt(PrologueProgressKey, (int)PrologueProgress.Unseen);

    [Inject]
    public void Construct(IRunSessionCoordinator runs, IRunSaveRepository repository, RunProfileStore profiles)
    {
        _runs = runs;
        _repository = repository;
        _profiles = profiles;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTitle() => _titleDismissed = false;

    private void Start()
    {
        if (_runs == null)
        {
            RunSaveLog.Error(RunSaveLog.Menu, "Main menu dependencies were not injected.", this);
            enabled = false;
            return;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        _screens = new MainMenuScreens(_canvas.transform, _font, _backdrop, _titleBackground, _titleScanlines,
            _logo, _scanlines, _loadingTips, _tipInterval, LeaveTitle, ConfirmModal, CancelModal);
        _music = FindFirstObjectByType<MusicZoneManager>();
        GameAudioSettings.ApplyMasterVolume();
        CreateVideoPlayer();
        ConfigureProfileMenu();

        if (_titleDismissed)
            ShowMain();
        else
            ShowTitle();
    }

    private void ConfigureProfileMenu()
    {
        _mainButtons = _settingsButton.transform.parent.gameObject.AddComponent<CanvasGroup>();
        _profileView = Instantiate(_profilePrefab, _canvas.transform, false);
        _profileView.Configure(_profiles, RefreshProfile, ShowMain, ConfirmProfileAction);
        _profileView.gameObject.SetActive(false);

        _profilesButton = Instantiate(_settingsButton, _settingsButton.transform.parent);
        _profilesButton.name = "ProfilesButton";
        _profilesButton.onClick = new Button.ButtonClickedEvent();
        _profilesButton.onClick.AddListener(OpenProfiles);
        _profileButtonText = _profilesButton.GetComponentInChildren<TMP_Text>();
        var settingsRect = (RectTransform)_settingsButton.transform;
        var exitRect = (RectTransform)_exitButton.transform;
        var profilesRect = (RectTransform)_profilesButton.transform;
        profilesRect.anchoredPosition = exitRect.anchoredPosition;
        exitRect.anchoredPosition += exitRect.anchoredPosition - settingsRect.anchoredPosition;
        _profilesButton.transform.SetSiblingIndex(_exitButton.transform.GetSiblingIndex());
        RefreshProfile();
    }

    private void RefreshProfile()
    {
        int index = 0;
        foreach (string id in _profiles.Ids)
        {
            index++;
            if (id == _profiles.SelectedId)
                break;
        }

        _profileButtonText.text = $"Profile {index:00}";
        _profilesButton.GetComponent<OnSelectEffect>()?.RefreshCaption();
        _continueButton.interactable = CanContinue();
    }

    private bool CanContinue() => _repository.Exists &&
        _repository.TryLoad(out RunSaveFile save, out _, out _) && save.IsActive && save.checkpoint.hasCheckpoint;

    private void ShowTitle()
    {
        _current = Screen.Title;
        _mainRoot.SetActive(false);
        _screens.Title.SetActive(true);
        _titleInput = InputSystem.onAnyButtonPress.CallOnce(_ => LeaveTitle());
    }

    private void LeaveTitle()
    {
        if (_current != Screen.Title)
            return;

        _titleDismissed = true;
        _titleDismissedFrame = Time.frameCount;
        _titleInput?.Dispose();
        _titleInput = null;
        ShowMain(false);
        FocusMainNextFrame().Forget();
    }

    private async UniTask FocusMainNextFrame()
    {
        await UniTask.NextFrame(destroyCancellationToken);
        if (_current == Screen.Main && !_screens.ModalVisible)
            FocusMain();
    }

    private void ShowMain() => ShowMain(true);

    private void ShowMain(bool focus)
    {
        _current = Screen.Main;
        _screens.Title.SetActive(false);
        _screens.Loading.SetActive(false);
        _screens.Video.SetActive(false);
        _settingsRoot.SetActive(false);
        _profileView.gameObject.SetActive(false);
        _mainRoot.SetActive(true);
        _mainButtons.interactable = true;
        _mainButtons.blocksRaycasts = true;
        _music?.SetSuspended(false);
        RefreshProfile();
        if (focus)
            FocusMain();
    }

    private void FocusMain()
    {
        if (_continueButton.interactable)
            _continueButton.Select();
        else
            _startButton.Select();
    }

    private void OpenProfiles()
    {
        if (_current != Screen.Main || _screens.ModalVisible)
            return;

        _current = Screen.Profiles;
        _mainButtons.interactable = false;
        _mainButtons.blocksRaycasts = false;
        _profileView.transform.SetAsLastSibling();
        _profileView.gameObject.SetActive(true);
        _profileView.FocusSelected();
    }

    public void OpenSettings()
    {
        if (_current != Screen.Main || _screens.ModalVisible)
            return;

        _current = Screen.Settings;
        _mainRoot.SetActive(false);
        _settingsRoot.SetActive(true);
        _masterSlider.Select();
    }

    public void CloseSettings()
    {
        if (_current == Screen.Settings && !_screens.ModalVisible)
            ShowMain();
    }

    public void PlayGame()
    {
        if (_current != Screen.Main || _screens.ModalVisible || _runs.IsBusy)
            return;

        if (_continueButton.interactable)
        {
            ShowModal("NEW RUN", "Replace the active run in this profile?", BeginNewRun);
            return;
        }

        BeginNewRun();
    }

    private void BeginNewRun()
    {
        if (Progress != PrologueProgress.Unseen)
        {
            ShowEngineerSelection();
            return;
        }

        PreparePrologue(false);
    }

    private void ShowEngineerSelection()
    {
        _current = Screen.Selection;
        _screens.Loading.SetActive(false);
        _screens.Video.SetActive(false);
        _mainRoot.SetActive(false);
        _engineerSelection.OpenForNewRun(OnEngineerConfirmed, ShowMain);
    }

    private void OnEngineerConfirmed()
    {
        if (Progress == PrologueProgress.Completed)
            EnterGameplayAsync(false).Forget();
        else
            PreparePrologue(true);
    }

    public void ContinueGame()
    {
        if (_current == Screen.Main && !_screens.ModalVisible && !_runs.IsBusy && _continueButton.interactable)
            EnterGameplayAsync(true).Forget();
    }

    private async UniTask EnterGameplayAsync(bool resume)
    {
        if (resume || !_runs.IsNewRunSceneReady)
        {
            _screens.Video.SetActive(false);
            ShowLoading("LOADING FACILITY");
            await UniTask.NextFrame(destroyCancellationToken);
        }
        else
        {
            _current = Screen.Loading;
        }

        RunSaveOperationResult result = resume
            ? await _runs.ContinueRunAsync()
            : await _runs.StartNewRunAsync();

        if (result.Succeeded)
            return;

        RunSaveLog.Error(RunSaveLog.Menu, result.Error);
        if (this != null)
        {
            _preloadStarted = false;
            ShowMain();
            ShowModal("LOAD ERROR", result.Error, null);
        }
    }

    private void CreateVideoPlayer()
    {
        var audio = gameObject.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;

        _video = gameObject.AddComponent<VideoPlayer>();
        _video.playOnAwake = false;
        _video.source = VideoSource.Url;
        _video.renderMode = VideoRenderMode.APIOnly;
        _video.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _video.controlledAudioTrackCount = 1;
        _video.EnableAudioTrack(0, true);
        _video.SetTargetAudioSource(0, audio);
        _video.waitForFirstFrame = true;
        _video.skipOnDrop = true;
        _video.isLooping = false;
        _video.prepareCompleted += OnVideoPrepared;
        _video.frameReady += OnFirstVideoFrame;
        _video.loopPointReached += OnVideoEnded;
        _video.errorReceived += OnVideoError;
    }

    private void PreparePrologue(bool ending)
    {
        _playingEnding = ending;
        ShowLoading("LOADING PROLOGUE");
        _music?.SetSuspended(true);

        string fileName = ending ? AfterSelectionFile : BeforeSelectionFile;
        string path = Path.Combine(Application.streamingAssetsPath, "Prologue", fileName);
        if (!File.Exists(path))
        {
            OnVideoError(_video, $"Missing prologue video: {fileName}");
            return;
        }

        _waitingForVideo = true;
        _videoDeadline = Time.unscaledTime + VideoStartupTimeout;
        _video.url = new Uri(path).AbsoluteUri;
        _video.sendFrameReadyEvents = true;
        _video.Prepare();
    }

    private void OnVideoPrepared(VideoPlayer player)
    {
        if (_waitingForVideo)
            player.Play();
    }

    private void OnFirstVideoFrame(VideoPlayer player, long frame)
    {
        if (!_waitingForVideo || player.texture == null)
            return;

        _waitingForVideo = false;
        player.sendFrameReadyEvents = false;
        _current = Screen.Prologue;
        _screens.ShowVideo(player.texture);

        if (!_playingEnding || _preloadStarted)
            return;

        RunSaveOperationResult preload = _runs.PreloadNewRun();
        _preloadStarted = preload.Succeeded;
        if (!preload.Succeeded)
            RunSaveLog.Error(RunSaveLog.Menu, preload.Error);
    }

    private void OnVideoEnded(VideoPlayer player)
    {
        if (_current != Screen.Prologue)
            return;

        player.Stop();
        _screens.VideoImage.texture = null;
        PlayerPrefs.SetInt(PrologueProgressKey,
            (int)(_playingEnding ? PrologueProgress.Completed : PrologueProgress.SelectionReached));
        PlayerPrefs.Save();
        if (_playingEnding)
            EnterGameplayAsync(false).Forget();
        else
            ShowEngineerSelection();
    }

    private void OnVideoError(VideoPlayer player, string error)
    {
        _waitingForVideo = false;
        player.Stop();
        _screens.VideoImage.texture = null;
        _screens.Video.SetActive(false);
        ShowLoading("PROLOGUE");
        RunSaveLog.Error(RunSaveLog.Menu, error, this);

        bool requiresQuit = _preloadStarted;
        ShowModal("PROLOGUE ERROR", "The prologue could not be played.",
            () => PreparePrologue(_playingEnding), requiresQuit ? QuitApplication : ShowMain,
            "Retry", requiresQuit ? "Quit" : "Back");
    }

    private void ShowLoading(string status)
    {
        _current = Screen.Loading;
        ClearFocus();
        _mainRoot.SetActive(false);
        _screens.ShowLoading(status);
    }

    public void ExitGame()
    {
        if (_current != Screen.Main && _current != Screen.Settings)
            return;

        ShowModal("QUIT", "Select a button >Yes or >No\n\n>Yes leave game\n>No do not leave", QuitApplication);
    }

    private static void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ConfirmProfileAction(string title, string message, Action confirm) => ShowModal(title, message, confirm);

    private void ShowModal(string title, string message, Action confirm,
        Action cancel = null, string yes = "Yes", string no = "No")
    {
        _modalPreviousFocus = EventSystem.current?.currentSelectedGameObject;
        _confirm = confirm;
        _cancel = cancel;
        _screens.ShowModal(title, message, confirm == null ? string.Empty : yes, confirm == null ? "OK" : no);
    }

    private void ConfirmModal() => CloseModal(_confirm);
    private void CancelModal() => CloseModal(_cancel);

    private void CloseModal(Action afterClose)
    {
        _screens.HideModal();
        if (_modalPreviousFocus != null && _modalPreviousFocus.activeInHierarchy)
            EventSystem.current?.SetSelectedGameObject(_modalPreviousFocus);
        else
            ClearFocus();

        _modalPreviousFocus = null;
        _confirm = null;
        _cancel = null;
        afterClose?.Invoke();
    }

    private static void ClearFocus() => EventSystem.current?.SetSelectedGameObject(null);

    private void Update()
    {
        if (_screens == null)
            return;

        _screens.Tick();
        if (_waitingForVideo && Time.unscaledTime >= _videoDeadline)
            OnVideoError(_video, "Timed out preparing the prologue video.");

        bool backPressed = Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true;
        if (!backPressed || _titleDismissedFrame == Time.frameCount)
            return;

        if (_screens.ModalVisible)
        {
            CancelModal();
            return;
        }

        switch (_current)
        {
            case Screen.Main: ExitGame(); break;
            case Screen.Profiles: _profileView.OnCloseProfilesWindow(); break;
            case Screen.Settings: CloseSettings(); break;
            case Screen.Selection: _engineerSelection.Close(); break;
        }
    }

    private void OnDestroy()
    {
        _titleInput?.Dispose();
        if (_video == null)
            return;

        _video.prepareCompleted -= OnVideoPrepared;
        _video.frameReady -= OnFirstVideoFrame;
        _video.loopPointReached -= OnVideoEnded;
        _video.errorReceived -= OnVideoError;
    }
}
