using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Failsafe.Scripts.SaveSystem
{
    public sealed class RunProfileStore
    {
        public const int MaxNameLength = 24;
        private const string PreferencesKey = "RunProfiles";
        private const string OriginalProfileId = "default";

        [Serializable]
        private sealed class ProfileData
        {
            public List<string> ids = new List<string> { OriginalProfileId };
            public List<string> names = new List<string>();
            public string selectedId = OriginalProfileId;
        }

        private readonly ProfileData _data;

        public RunProfileStore()
        {
            string json = PlayerPrefs.GetString(PreferencesKey, string.Empty);
            _data = (string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<ProfileData>(json))
                ?? new ProfileData();

            _data.ids ??= new List<string> { OriginalProfileId };
            _data.names ??= new List<string>();
            if (_data.names.Count > _data.ids.Count)
                _data.names.RemoveRange(_data.ids.Count, _data.names.Count - _data.ids.Count);

            for (int i = 0; i < _data.ids.Count; i++)
            {
                string defaultName = $"Profile {i + 1:00}";
                if (i == _data.names.Count)
                    _data.names.Add(defaultName);
                else if (string.IsNullOrWhiteSpace(_data.names[i]))
                    _data.names[i] = defaultName;
            }

            if (!_data.ids.Contains(_data.selectedId))
                _data.selectedId = _data.ids.Count > 0 ? _data.ids[0] : string.Empty;
        }

        public IReadOnlyList<string> Ids => _data.ids;
        public string SelectedId => _data.selectedId;
        public int SelectedIndex => _data.ids.IndexOf(SelectedId);

        public string GetName(string profileId)
        {
            int index = _data.ids.IndexOf(profileId);
            return index < 0 ? string.Empty : _data.names[index];
        }

        internal static RunSaveRepository OpenRepository(string profileId)
        {
            // The first profile keeps the existing save and its backup.
            if (profileId == OriginalProfileId)
                return new RunSaveRepository();

            return new RunSaveRepository(Path.Combine(Application.persistentDataPath, "Profiles", profileId));
        }

        public void Select(string profileId)
        {
            if (!_data.ids.Contains(profileId) || _data.selectedId == profileId)
                return;

            _data.selectedId = profileId;
            Save();
        }

        public bool TryCreate(string name, out string error)
        {
            name = name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
            {
                error = $"Enter a profile name with 1 to {MaxNameLength} characters.";
                return false;
            }

            _data.selectedId = Guid.NewGuid().ToString("N");
            _data.ids.Add(_data.selectedId);
            _data.names.Add(name);
            Save();
            error = null;
            return true;
        }

        public bool TryDelete(string profileId, out string error)
        {
            int index = _data.ids.IndexOf(profileId);
            if (index < 0)
            {
                error = "This profile no longer exists.";
                return false;
            }

            if (!OpenRepository(profileId).TryDelete(out error))
                return false;

            _data.ids.RemoveAt(index);
            _data.names.RemoveAt(index);
            if (_data.selectedId == profileId)
                _data.selectedId = _data.ids.Count > 0 ? _data.ids[0] : string.Empty;

            Save();
            return true;
        }

        private void Save()
        {
            PlayerPrefs.SetString(PreferencesKey, JsonUtility.ToJson(_data));
            PlayerPrefs.Save();
        }
    }

    public sealed class ProfileRunSaveRepository : IRunSaveRepository
    {
        private const string NoProfile = "Select a profile first.";
        private readonly RunProfileStore _profiles;
        private string _profileId;
        private RunSaveRepository _repository;

        public ProfileRunSaveRepository(RunProfileStore profiles)
        {
            _profiles = profiles;
        }

        private RunSaveRepository Repository
        {
            get
            {
                if (_profileId != _profiles.SelectedId)
                {
                    _profileId = _profiles.SelectedId;
                    _repository = string.IsNullOrEmpty(_profileId) ? null : RunProfileStore.OpenRepository(_profileId);
                }

                return _repository;
            }
        }

        public string SavePath => Repository?.SavePath;
        public string BackupPath => Repository?.BackupPath;
        public bool Exists => Repository?.Exists == true;

        public bool TryLoad(out RunSaveFile save, out bool loadedFromBackup, out string error)
        {
            if (TryGetRepository(out RunSaveRepository repository, out error))
                return repository.TryLoad(out save, out loadedFromBackup, out error);

            save = null;
            loadedFromBackup = false;
            return false;
        }

        public bool TrySave(RunSaveFile save, out string error) =>
            TryGetRepository(out RunSaveRepository repository, out error) && repository.TrySave(save, out error);

        public bool TryMarkRunEnded(string runId, long endedAt, string reason, out string error) =>
            TryGetRepository(out RunSaveRepository repository, out error) &&
            repository.TryMarkRunEnded(runId, endedAt, reason, out error);

        public bool TryDelete(out string error) =>
            TryGetRepository(out RunSaveRepository repository, out error) && repository.TryDelete(out error);

        private bool TryGetRepository(out RunSaveRepository repository, out string error)
        {
            repository = Repository;
            error = repository == null ? NoProfile : null;
            return repository != null;
        }
    }
}
