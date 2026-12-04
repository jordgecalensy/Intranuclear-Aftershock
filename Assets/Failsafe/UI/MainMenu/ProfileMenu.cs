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
    private Action<string, string, Action> _confirm;
    private readonly Dictionary<Profile, string> _profileIds = new();

    public void Configure(
        RunProfileStore store,
        Action onChanged,
        Action onClosed,
        Action<string, string, Action> confirm)
    {
        _store = store;
        _onChanged = onChanged;
        _onClosed = onClosed;
        _confirm = confirm;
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
            _profiles.Add(profile);
            _profileIds.Add(profile, id);

            if (id == _store.SelectedId)
                _selectedProfile = profile;
        }

        RerenderProfiles();
    }

    public void FocusSelected()
    {
        Button button = _selectedProfile != null
            ? _selectedProfile.GetComponentInChildren<Button>()
            : _buttonNewProfile.GetComponent<Button>();
        button?.Select();
    }
        
    public void OnCreateNewProfile()
    {
        if (_store != null)
        {
            _store.Create();
            LoadProfiles();
            _onChanged();
            FocusSelected();
            return;
        }

        Profile newProfile = Instantiate(_profilePrefab, _profileScrollContent);
        _profiles.Add(newProfile);
        RerenderProfiles();
        
        
    }

    public void RerenderProfiles()
    {
        for (int i = 0; i < _profiles.Count; i++)
        {
            _profiles[i].SetData(i+1);
            _profiles[i].DeselectProfile();
            if(_selectedProfile!= null && _selectedProfile == _profiles[i])
                _profiles[i].ShowSelectedProfile();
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
            _confirm("DELETE PROFILE", "Delete this profile and its saved run?", () =>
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
