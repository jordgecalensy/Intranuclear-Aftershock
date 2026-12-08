using System;
using Failsafe.UI.MainMenu.Popup;
using Failsafe.Scripts.SaveSystem;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;



public class ProfileMenu : MonoBehaviour
{
    [SerializeField] Popup _popup;
    
    [SerializeField] Transform _profileScrollContent;
    [SerializeField] Profile _profilePrefab;
    [SerializeField] Transform _buttonNewProfile;
    
    [SerializeField] List<Profile> _profiles = new List<Profile>();
    Profile _selectedProfile;
    
    public UnityEvent OnProfileStartDrag;
    public UnityEvent OnProfileEndDrag;
   
    
    //переменная чтобы удалять конкретно подписанный лямбда-метод из подписчиков поп-апа
    private UnityAction lambdaFunc;

    private RunProfileStore _store;
    private Action _onChanged;
    private Action _onClosed;
    private Action _focusCreate;
    private Action<Action<string>> _requestName;
    private Action<string, string, Action> _confirm;
    private ScrollRect _scroll;
    private readonly Dictionary<Profile, string> _profileIds = new();

    public void Configure(
        RunProfileStore store,
        Action onChanged,
        Action onClosed,
        Action focusCreate,
        Action<Action<string>> requestName,
        Action<string, string, Action> confirm)
    {
        _store = store;
        _onChanged = onChanged;
        _onClosed = onClosed;
        _focusCreate = focusCreate;
        _requestName = requestName;
        _confirm = confirm;
        _scroll = _profileScrollContent.GetComponentInParent<ScrollRect>();
        _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        // The prefab relies on the auto-expanding scrollbar to size its viewport.
        RectTransform viewport = _scroll.viewport;
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = new Vector2(-96f, 0f);

        _buttonNewProfile.gameObject.SetActive(false);
        var oldDelete = GetComponentInChildren<DeleteProfileDropzone>(true);
        if (oldDelete != null)
            oldDelete.gameObject.SetActive(false);

        LoadProfiles();
    }

    private void LoadProfiles()
    {
        foreach (Profile profile in _profiles)
        {
            profile.gameObject.SetActive(false);
            Destroy(profile.gameObject);
        }

        _profiles.Clear();
        _profileIds.Clear();
        _selectedProfile = null;
        foreach (string id in _store.Ids)
        {
            Profile profile = Instantiate(_profilePrefab, _profileScrollContent);
            profile.ConfigureManagedAppearance();
            _profiles.Add(profile);
            _profileIds.Add(profile, id);

            if (id == _store.SelectedId)
                _selectedProfile = profile;
        }

        RerenderProfiles();
    }

    public void FocusSelected()
    {
        if (_selectedProfile == null)
        {
            _focusCreate?.Invoke();
            return;
        }

        Canvas.ForceUpdateCanvases();
        _selectedProfile.GetComponent<Button>().Select();
        RevealProfile(_selectedProfile);
    }

    internal void RevealProfile(Profile row)
    {
        if (_scroll == null || _scroll.viewport == null)
            return;

        RectTransform viewport = _scroll.viewport;
        float scrollHeight = _scroll.content.rect.height - viewport.rect.height;
        if (scrollHeight <= 0f)
            return;

        Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, row.transform);
        float delta = bounds.max.y > viewport.rect.yMax
            ? bounds.max.y - viewport.rect.yMax
            : Mathf.Min(0f, bounds.min.y - viewport.rect.yMin);

        if (!Mathf.Approximately(delta, 0f))
            _scroll.verticalNormalizedPosition = Mathf.Clamp01(_scroll.verticalNormalizedPosition + delta / scrollHeight);
    }
        
    public void OnCreateNewProfile()
    {
        if (_store != null)
        {
            _requestName(CreateNamedProfile);
            return;
        }

        Profile newProfile = Instantiate(_profilePrefab, _profileScrollContent);
        _profiles.Add(newProfile);
        RerenderProfiles();
        
        
    }

    private void CreateNamedProfile(string name)
    {
        if (!_store.TryCreate(name, out string error))
        {
            _confirm("PROFILE ERROR", error, null);
            return;
        }

        LoadProfiles();
        _onChanged();
        FocusSelected();
    }

    public void RerenderProfiles()
    {
        for (int i = 0; i < _profiles.Count; i++)
        {
            Profile row = _profiles[i];
            if (_store != null)
                row.SetData(i + 1, _store.GetName(_profileIds[row]));
            else
                row.SetData(i + 1);

            if (_selectedProfile == row)
                row.ShowSelectedProfile();
            else
                row.DeselectProfile();
        }
        _buttonNewProfile.SetAsLastSibling();
    }
    public void OnCloseProfilesWindow()
    {
        gameObject.SetActive(false);
        _onClosed?.Invoke();
    }

    public bool IsThisProfileSelected(Profile profileToCheck)
    {
        return _selectedProfile == profileToCheck;
    }

    public void ConfirmDeleteSelectedProfile()
    {
        if (_selectedProfile != null)
            ConfirmDeleteProfile(_selectedProfile);
    }

    public void DeleteProfile(Profile clickedProfile)
    {
        _profiles.Remove(clickedProfile);
        if (_selectedProfile == clickedProfile)
            _selectedProfile = null;
        Destroy(clickedProfile.gameObject);
        
        RerenderProfiles();
    }

    public void ConfirmDeleteProfile(Profile profileToDelete)
    {
        if (_store != null)
        {
            string id = _profileIds[profileToDelete];
            _confirm("DELETE PROFILE", $"Delete \"{_store.GetName(id)}\" and its saved run?", () =>
            {
                if (!_store.TryDelete(id, out string error))
                {
                    _confirm("PROFILE ERROR", error, null);
                    return;
                }

                LoadProfiles();
                _onChanged();
                FocusSelected();
            });
            return;
        }

        _popup.Show();
        //подписываюсь к методу поп-апа через код, а не инспектор, ибо мне нужно передавать профиль, который будет удален
        //а это еще и можно сделать только с помощью лямбда-метода
        lambdaFunc = () =>
        {
            DeleteProfile(profileToDelete);
            //приходится удалять подписку ибо при следующем удалении уже другого профиля все еще будет попытка удалить уже удаленный профиль и будет NullReference
            _popup.onSubmit.RemoveListener(lambdaFunc);
        };
        _popup.onSubmit.AddListener(lambdaFunc);
        //на onCancel тоже надо подписывать удаление подписчика, иначе при следующем удалении удалятся 2 профиля сразу
        _popup.onCancel.AddListener(() => _popup.onSubmit.RemoveListener(lambdaFunc));
    }
    
    public void ProfileClickAction(Profile clickedProfile)
    {
        _selectedProfile = clickedProfile;
        if (_store != null)
        {
            _store.Select(_profileIds[clickedProfile]);
            _onChanged();
        }

        RerenderProfiles();
    }
    

    public int GetProfileIndex(Profile _profileToCheck)
    {
        return _profiles.IndexOf(_profileToCheck);
    }

    public void ReturnProfileToContainer(Transform profileReturnTo)
    {
        profileReturnTo.SetParent(_profileScrollContent);
        profileReturnTo.SetSiblingIndex(GetProfileIndex(profileReturnTo.GetComponent<Profile>()));
        RerenderProfiles();
    }
}
