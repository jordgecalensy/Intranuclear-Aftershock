using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Failsafe.Scripts.SaveSystem
{
    public sealed class RunProfileStore
    {
        private const string PreferencesKey = "RunProfiles";
        private const string OriginalProfileId = "default";

        [Serializable]
        private sealed class ProfileData
        {
            public List<string> ids = new List<string> { OriginalProfileId };
            public string selectedId = OriginalProfileId;
        }

        private readonly ProfileData _data;

        public RunProfileStore()
        {
            string json = PlayerPrefs.GetString(PreferencesKey, string.Empty);
            _data = (string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<ProfileData>(json))
                ?? new ProfileData();

            if (_data.ids.Count == 0)
                _data.ids.Add(Guid.NewGuid().ToString("N"));

            if (!_data.ids.Contains(_data.selectedId))
                _data.selectedId = _data.ids[0];
        }

        public IReadOnlyList<string> Ids => _data.ids;
        public string SelectedId => _data.selectedId;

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

        public void Create()
        {
            _data.selectedId = Guid.NewGuid().ToString("N");
            _data.ids.Add(_data.selectedId);
            Save();
        }

        public bool TryDelete(string profileId, out string error)
        {
            if (!_data.ids.Contains(profileId))
            {
                error = "This profile no longer exists.";
                return false;
            }

            if (!OpenRepository(profileId).TryDelete(out error))
                return false;

            _data.ids.Remove(profileId);
            if (_data.ids.Count == 0)
                _data.ids.Add(Guid.NewGuid().ToString("N"));

            if (_data.selectedId == profileId)
                _data.selectedId = _data.ids[0];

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
                if (_repository == null || _profileId != _profiles.SelectedId)
                {
                    _profileId = _profiles.SelectedId;
                    _repository = RunProfileStore.OpenRepository(_profileId);
                }

                return _repository;
            }
        }

        public string SavePath => Repository.SavePath;
        public string BackupPath => Repository.BackupPath;
        public bool Exists => Repository.Exists;

        public bool TryLoad(out RunSaveFile save, out bool loadedFromBackup, out string error) =>
            Repository.TryLoad(out save, out loadedFromBackup, out error);

        public bool TrySave(RunSaveFile save, out string error) => Repository.TrySave(save, out error);

        public bool TryMarkRunEnded(string runId, long endedAt, string reason, out string error) =>
            Repository.TryMarkRunEnded(runId, endedAt, reason, out error);

        public bool TryDelete(out string error) => Repository.TryDelete(out error);
    }
}
