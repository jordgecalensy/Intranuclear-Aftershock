using System;
using System.IO;
using Cysharp.Threading.Tasks;
using Failsafe.Music;
using Failsafe.Scripts.SaveSystem;
using Failsafe.UI.MainMenuNew;
using Failsafe.UI.Terminal;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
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
    private enum ProloguePlayback { Opening, Ending, CreditsOpening, CreditsEnding }

    [SerializeField] private Canvas _canvas;
    [SerializeField] private GameObject _mainRoot;
    [SerializeField] private RectTransform _mainBackground;
    [SerializeField] private GameObject _settingsRoot;
    [SerializeField] private Button _continueButton;
    [SerializeField] private Button _creditsButton;
    [SerializeField] private Slider _masterSlider;
    [SerializeField] private ProfileMenu _profilePrefab;
    [SerializeField] private Texture2D _profileActionFrame;
    [SerializeField] private Texture2D _profilePlayIcon;
    [SerializeField] private Texture2D _profileCreateIcon;
    [SerializeField] private Texture2D _profileDeleteIcon;
    [SerializeField] private EngineerSelectionView _engineerSelection;
    [SerializeField] private TMP_FontAsset _font;
    [SerializeField] private Texture2D _backdrop;
    [SerializeField] private Texture2D _titleBackground;
    [SerializeField] private Texture2D _titleScanlines;
    [SerializeField] private Texture2D _logo;
    [SerializeField] private Texture2D _scanlines;
    [SerializeField] private LoadingTipPool _loadingTips;
    [SerializeField, Min(0f)] private float _gameplayFadeSeconds = 0.65f;

    private static bool _titleDismissed;
    private IRunSessionCoordinator _runs;
    private IRunSaveRepository _repository;
    private RunProfileStore _profiles;
    private MainMenuScreens _screens;
    private ProfileMenu _profileView;
    private ProfileActions _profileActions;
    private RunSaveFile _selectedProfileSave;
    private OnSelectEffect _continueHighlight;
    private CanvasGroup _mainButtons;
    private MusicZoneManager _music;
    private VideoPlayer _video;
    private IDisposable _titleInput;
    private Action _confirm;
    private Action<string> _confirmName;
    private Action _cancel;
    private GameObject _modalPreviousFocus;
    private Screen _current;
    private ProloguePlayback _playback;
    private bool _waitingForVideo;
    private bool _preloadStarted;
    private int _titleDismissedFrame = -1;
    private float _videoDeadline;

    private PrologueProgress Progress =>
        (PrologueProgress)PlayerPrefs.GetInt(PrologueProgressKey, (int)PrologueProgress.Unseen);

    private bool IsCreditsPlayback => _playback is ProloguePlayback.CreditsOpening or ProloguePlayback.CreditsEnding;

    [Inject]
    public void Construct(IRunSessionCoordinator runs, IRunSaveRepository repository, RunProfileStore profiles)
    {
        _runs = runs;
        _repository = repository;
        _profiles = profiles;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTitle() => _titleDismissed = false;

    internal static void SkipTitleOnReturn() => _titleDismissed = true;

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
            _logo, _scanlines, _loadingTips, LeaveTitle, ConfirmModal, CancelModal);
        MainMenuScreens.DecorateMainBackground(_mainBackground, _titleScanlines);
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
        _mainButtons = _continueButton.transform.parent.gameObject.AddComponent<CanvasGroup>();
        _continueHighlight = _continueButton.GetComponent<OnSelectEffect>();
        _profileView = Instantiate(_profilePrefab, _canvas.transform, false);
        _profileActions = _screens.CreateProfileActions(_profileView.transform, _scanlines, _profileActionFrame,
            _profilePlayIcon, _profileCreateIcon, _profileDeleteIcon, PlaySelectedProfile,
            _profileView.OnCreateNewProfile, _profileView.ConfirmDeleteSelectedProfile);
        _profileView.Configure(_profiles, RefreshProfile, ShowMain, _profileActions.FocusCreate,
            PromptForProfileName, ConfirmProfileAction);
        _profileView.gameObject.SetActive(false);

        RefreshProfile();
    }

    private void RefreshProfile()
    {
        _selectedProfileSave = ReadSelectedProfileSave();
        _profileActions.ShowProfile(_profiles.SelectedIndex >= 0, _selectedProfileSave);
    }

    private RunSaveFile ReadSelectedProfileSave()
    {
        return _repository.Exists && _repository.TryLoad(out RunSaveFile save, out _, out _) ? save : null;
    }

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
        _continueHighlight.SetHighlightPinned(false);
        _music?.SetSuspended(false);
        RefreshProfile();
        if (focus)
            FocusMain();
    }

    private void FocusMain() => _continueButton.Select();

    public void OpenProfiles()
    {
        if (_current != Screen.Main || _screens.ModalVisible || _runs.IsBusy)
            return;

        _current = Screen.Profiles;
        _mainButtons.interactable = false;
        _mainButtons.blocksRaycasts = false;
        _profileView.transform.SetAsLastSibling();
        _profileView.gameObject.SetActive(true);
        _profileView.FocusSelected();
        _continueHighlight.SetHighlightPinned(true);
    }

    private void PlaySelectedProfile()
    {
        if (_current != Screen.Profiles || _screens.ModalVisible || _runs.IsBusy || _profiles.SelectedIndex < 0)
            return;

        ShowMain(false);
        if (_selectedProfileSave?.IsActive == true && _selectedProfileSave.checkpoint?.hasCheckpoint == true)
            EnterGameplayAsync(true).Forget();
        else
            PlayGame();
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

        if (_profiles.SelectedIndex < 0)
        {
            OpenProfiles();
            return;
        }

        if (_selectedProfileSave?.IsActive == true)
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

        PreparePrologue(ProloguePlayback.Opening);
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
            PreparePrologue(ProloguePlayback.Ending);
    }

    public void PlayCredits()
    {
        if (_current == Screen.Main && !_screens.ModalVisible && !_runs.IsBusy)
            PreparePrologue(ProloguePlayback.CreditsOpening);
    }

    private async UniTask EnterGameplayAsync(bool resume)
    {
        if (resume || !_runs.IsNewRunSceneReady)
        {
            _screens.Video.SetActive(false);
            ShowLoading();
            await UniTask.NextFrame(destroyCancellationToken);
        }
        else
        {
            _current = Screen.Loading;
        }

        // Cover the new scene before its first render, keeping the loading panel visible until then.
        float duration = _gameplayFadeSeconds;
        ScreenFadeView fade = null;
        void CoverScene(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
                return;

            SceneManager.sceneLoaded -= CoverScene;
            if (duration > 0f)
                fade = ScreenFadeView.Create(1f);
        }

        RunSaveOperationResult result;
        SceneManager.sceneLoaded += CoverScene;
        try
        {
            result = resume
                ? await _runs.ContinueRunAsync()
                : await _runs.StartNewRunAsync();

            if (result.Succeeded)
            {
                await UniTask.NextFrame();
                if (fade != null)
                    await fade.FadeTo(0f, duration).ToUniTask(cancellationToken: fade.destroyCancellationToken);
                return;
            }
        }
        finally
        {
            SceneManager.sceneLoaded -= CoverScene;
            if (fade != null)
                Destroy(fade.gameObject);
        }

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

    private void PreparePrologue(ProloguePlayback playback)
    {
        _playback = playback;
        _screens.Video.SetActive(false);
        ShowLoading();
        _music?.SetSuspended(true);

        _waitingForVideo = true;
        bool ending = playback is ProloguePlayback.Ending or ProloguePlayback.CreditsEnding;
        string fileName = ending ? AfterSelectionFile : BeforeSelectionFile;
        string path = Path.Combine(Application.streamingAssetsPath, "Prologue", fileName);
        if (!File.Exists(path))
        {
            OnVideoError(_video, $"Missing prologue video: {fileName}");
            return;
        }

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

        if (_playback != ProloguePlayback.Ending || _preloadStarted)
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

        if (_playback == ProloguePlayback.CreditsEnding)
        {
            ReturnFromCredits();
            return;
        }

        _current = Screen.Loading;
        StopVideo(player);
        if (_playback == ProloguePlayback.CreditsOpening)
        {
            PreparePrologue(ProloguePlayback.CreditsEnding);
            return;
        }

        bool ending = _playback == ProloguePlayback.Ending;
        PlayerPrefs.SetInt(PrologueProgressKey,
            (int)(ending ? PrologueProgress.Completed : PrologueProgress.SelectionReached));
        PlayerPrefs.Save();
        if (ending)
            EnterGameplayAsync(false).Forget();
        else
            ShowEngineerSelection();
    }

    private void OnVideoError(VideoPlayer player, string error)
    {
        if (!_waitingForVideo && _current != Screen.Prologue)
            return;

        RunSaveLog.Error(RunSaveLog.Menu, error, this);
        if (IsCreditsPlayback)
        {
            ReturnFromCredits();
            ShowModal("CREDITS ERROR", "The credits video could not be played.", null);
            return;
        }

        _current = Screen.Loading;
        StopVideo(player);
        _screens.Video.SetActive(false);
        ShowLoading();

        ProloguePlayback playback = _playback;
        bool requiresQuit = _preloadStarted;
        ShowModal("PROLOGUE ERROR", "The prologue could not be played.",
            () => PreparePrologue(playback), requiresQuit ? QuitApplication : ShowMain,
            "Retry", requiresQuit ? "Quit" : "Back");
    }

    private void ReturnFromCredits()
    {
        _current = Screen.Main;
        _playback = ProloguePlayback.Opening;
        StopVideo(_video);
        ShowMain(false);
        _creditsButton.Select();
    }

    private void StopVideo(VideoPlayer player)
    {
        _waitingForVideo = false;
        player.sendFrameReadyEvents = false;
        player.Stop();
        _screens.VideoImage.texture = null;
    }

    private void ShowLoading()
    {
        _current = Screen.Loading;
        ClearFocus();
        _mainRoot.SetActive(false);
        _screens.ShowLoading();
    }

    public void ExitGame()
    {
        if (_current != Screen.Main && _current != Screen.Settings)
            return;

        ShowModal("QUIT", "Select a button >Yes or >No\n\n>Yes leave game\n>No do not leave", QuitApplication);
    }

    internal static void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ConfirmProfileAction(string title, string message, Action confirm) => ShowModal(title, message, confirm);

    private void PromptForProfileName(Action<string> onCreate) =>
        ShowModal("CREATE PROFILE", "Profile name", null, yes: "Create", no: "Cancel", confirmName: onCreate);

    private void ShowModal(string title, string message, Action confirm,
        Action cancel = null, string yes = "Yes", string no = "No", Action<string> confirmName = null)
    {
        _modalPreviousFocus = EventSystem.current?.currentSelectedGameObject;
        _confirm = confirm;
        _confirmName = confirmName;
        _cancel = cancel;
        bool hasConfirmation = confirm != null || confirmName != null;
        _screens.ShowModal(title, message, hasConfirmation ? yes : string.Empty,
            hasConfirmation ? no : "OK", confirmName != null);
    }

    private void ConfirmModal()
    {
        if (_confirmName == null)
        {
            CloseModal(_confirm);
            return;
        }

        string name = _screens.ProfileName.Trim();
        if (name.Length == 0)
            return;

        Action<string> confirmName = _confirmName;
        CloseModal(() => confirmName(name));
    }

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
        _confirmName = null;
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

        if (IsCreditsPlayback)
        {
            ReturnFromCredits();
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
