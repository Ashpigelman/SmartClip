using System.IO.Compression;
using System.Text.Json;
using Microsoft.Win32;
using SmartClip.Models;
using SmartClip.Native;
using Windows.ApplicationModel;

namespace SmartClip.Services;

/// <summary>
/// Manages multi-profile clipboard history, static/pinned items, app shortcuts,
/// PNG image storage/cleanup, atomic JSON persistence under %LocalAppData%\SmartClip,
/// and Windows HKCU Startup registration.
/// </summary>
internal sealed class StorageService
{
    private const string RunRegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValueName = "SmartClip";
    private const string MsixStartupTaskId = "SmartClipStartup";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _dataDir;
    private readonly string _profilesRootDir;
    private readonly string _settingsPath;
    private readonly object _ioLock = new();

    private ProfileData _activeData = new();

    public string? ActiveClipId { get; private set; }
    public AppSettings Settings { get; private set; } = new();

    public ProfileInfo ActiveProfile =>
        Settings.Profiles.FirstOrDefault(p => p.Id == Settings.ActiveProfileId)
        ?? Settings.Profiles[0];

    public StorageService()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _dataDir = Path.Combine(localAppData, "SmartClip");
        _profilesRootDir = Path.Combine(_dataDir, "profiles");
        _settingsPath = Path.Combine(_dataDir, "settings.json");

        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(_profilesRootDir);

        LoadSettings();
        MigrateLegacyHistoryIfNeeded();
        LoadActiveProfileData();
    }

    private string GetProfileDir(string profileId) => Path.Combine(_profilesRootDir, profileId);
    private string GetProfileFilePath(string profileId) => Path.Combine(GetProfileDir(profileId), "profile.json");
    private string GetProfileImagesDir(string profileId) => Path.Combine(GetProfileDir(profileId), "images");

    public string? GetImagePath(string? imageFileName)
    {
        if (string.IsNullOrWhiteSpace(imageFileName))
            return null;

        return Path.Combine(GetProfileImagesDir(Settings.ActiveProfileId), imageFileName);
    }

    public string? SaveImageBytes(string itemId, byte[] pngBytes)
    {
        try
        {
            string imagesDir = GetProfileImagesDir(Settings.ActiveProfileId);
            Directory.CreateDirectory(imagesDir);
            string fileName = $"{itemId}.png";
            string fullPath = Path.Combine(imagesDir, fileName);
            File.WriteAllBytes(fullPath, pngBytes);
            return fileName;
        }
        catch
        {
            return null;
        }
    }

    public IReadOnlyList<ClipItem> GetRecentItems()
    {
        lock (_ioLock)
        {
            return _activeData.Items.Where(i => !i.IsPinned).ToList();
        }
    }

    public IReadOnlyList<ClipItem> GetPinnedItems()
    {
        lock (_ioLock)
        {
            return _activeData.Items.Where(i => i.IsPinned).ToList();
        }
    }

    public IReadOnlyList<AppShortcut> GetShortcuts()
    {
        lock (_ioLock)
        {
            return _activeData.Shortcuts.ToList();
        }
    }

    public bool AddClip(ClipItem newItem)
    {
        lock (_ioLock)
        {
            // Avoid consecutive duplicate with most recent unpinned item
            ClipItem? topRecent = _activeData.Items.FirstOrDefault(i => !i.IsPinned);
            if (topRecent is not null && AreSameContent(topRecent, newItem))
            {
                if (newItem.Type == ClipItemType.Image)
                    TryDeleteImageLocked(newItem.ImageFileName);
                return false;
            }

            // If identical unpinned item already exists deeper in history, move it to top
            int existingIdx = _activeData.Items.FindIndex(i => !i.IsPinned && AreSameContent(i, newItem));
            if (existingIdx >= 0)
            {
                ClipItem old = _activeData.Items[existingIdx];
                if (old.Type == ClipItemType.Image)
                    TryDeleteImageLocked(old.ImageFileName);
                _activeData.Items.RemoveAt(existingIdx);
            }

            _activeData.Items.Insert(0, newItem);
            ActiveClipId = newItem.Id;

            // Enforce max unpinned history size (never evict Static/Pinned items)
            int unpinnedCount = 0;
            for (int i = 0; i < _activeData.Items.Count; i++)
            {
                if (_activeData.Items[i].IsPinned)
                    continue;

                unpinnedCount++;
                if (unpinnedCount > Settings.MaxHistoryItems)
                {
                    ClipItem evicted = _activeData.Items[i];
                    if (evicted.Type == ClipItemType.Image)
                        TryDeleteImageLocked(evicted.ImageFileName);
                    _activeData.Items.RemoveAt(i);
                    i--;
                }
            }

            SaveActiveProfileDataLocked();
            return true;
        }
    }

    public void PromoteToCurrent(string id)
    {
        lock (_ioLock)
        {
            int idx = _activeData.Items.FindIndex(i => i.Id == id);
            if (idx < 0)
                return;

            ClipItem item = _activeData.Items[idx];
            ActiveClipId = item.Id;

            // If it's a recent (unpinned) item, move it to the top of Recent history
            if (!item.IsPinned && idx > 0)
            {
                _activeData.Items.RemoveAt(idx);
                _activeData.Items.Insert(0, item);
                SaveActiveProfileDataLocked();
            }
        }
    }

    public void AddManualStaticText(string text, string? alias = null)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        lock (_ioLock)
        {
            _activeData.Items.Add(new ClipItem
            {
                Type = ClipItemType.Text,
                TextContent = text,
                Preview = ClipItem.BuildPreview(text),
                Alias = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim(),
                IsPinned = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            SaveActiveProfileDataLocked();
        }
    }

    public void SetPin(string id, bool pinned)
    {
        lock (_ioLock)
        {
            ClipItem? item = _activeData.Items.FirstOrDefault(i => i.Id == id);
            if (item is null)
                return;

            item.IsPinned = pinned;
            SaveActiveProfileDataLocked();
        }
    }

    public void TogglePin(string id)
    {
        lock (_ioLock)
        {
            ClipItem? item = _activeData.Items.FirstOrDefault(i => i.Id == id);
            if (item is null)
                return;

            item.IsPinned = !item.IsPinned;
            SaveActiveProfileDataLocked();
        }
    }

    public void SetAlias(string id, string? alias)
    {
        lock (_ioLock)
        {
            ClipItem? item = _activeData.Items.FirstOrDefault(i => i.Id == id);
            if (item is null)
                return;

            item.Alias = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim();
            SaveActiveProfileDataLocked();
        }
    }

    public void UpdateStaticItem(string id, string? newText, string? newAlias)
    {
        lock (_ioLock)
        {
            ClipItem? item = _activeData.Items.FirstOrDefault(i => i.Id == id);
            if (item is null)
                return;

            if (item.Type == ClipItemType.Text && !string.IsNullOrWhiteSpace(newText))
            {
                item.TextContent = newText;
                item.Preview = ClipItem.BuildPreview(newText);
            }

            item.Alias = string.IsNullOrWhiteSpace(newAlias) ? null : newAlias.Trim();
            SaveActiveProfileDataLocked();
        }
    }

    public bool MoveStaticItem(string id, int delta)
    {
        lock (_ioLock)
        {
            var pinnedIndices = new List<int>();
            for (int i = 0; i < _activeData.Items.Count; i++)
            {
                if (_activeData.Items[i].IsPinned)
                    pinnedIndices.Add(i);
            }

            int posInPinned = pinnedIndices.FindIndex(idx => _activeData.Items[idx].Id == id);
            int targetPosInPinned = posInPinned + delta;
            if (posInPinned < 0 || targetPosInPinned < 0 || targetPosInPinned >= pinnedIndices.Count)
                return false;

            int idxA = pinnedIndices[posInPinned];
            int idxB = pinnedIndices[targetPosInPinned];
            (_activeData.Items[idxA], _activeData.Items[idxB]) = (_activeData.Items[idxB], _activeData.Items[idxA]);

            SaveActiveProfileDataLocked();
            return true;
        }
    }

    public void RemoveItem(string id)
    {
        lock (_ioLock)
        {
            ClipItem? item = _activeData.Items.FirstOrDefault(i => i.Id == id);
            if (item is null)
                return;

            if (item.Type == ClipItemType.Image)
                TryDeleteImageLocked(item.ImageFileName);

            _activeData.Items.Remove(item);
            SaveActiveProfileDataLocked();
        }
    }

    public void ClearRecentHistory()
    {
        lock (_ioLock)
        {
            var toRemove = _activeData.Items.Where(i => !i.IsPinned).ToList();
            if (toRemove.Count == 0)
                return;

            foreach (ClipItem item in toRemove)
            {
                if (item.Type == ClipItemType.Image)
                    TryDeleteImageLocked(item.ImageFileName);
                _activeData.Items.Remove(item);
            }

            SaveActiveProfileDataLocked();
        }
    }

    public void KillAllStatic()
    {
        lock (_ioLock)
        {
            var toRemove = _activeData.Items.Where(i => i.IsPinned).ToList();
            if (toRemove.Count == 0)
                return;

            foreach (ClipItem item in toRemove)
            {
                if (item.Type == ClipItemType.Image)
                    TryDeleteImageLocked(item.ImageFileName);
                _activeData.Items.Remove(item);
            }

            SaveActiveProfileDataLocked();
        }
    }

    public void SaveShortcuts(List<AppShortcut> shortcuts)
    {
        lock (_ioLock)
        {
            _activeData.Shortcuts = shortcuts;
            SaveActiveProfileDataLocked();
        }
    }

    // --- Profile Management ---

    public void SwitchProfile(string profileId)
    {
        lock (_ioLock)
        {
            if (Settings.Profiles.All(p => p.Id != profileId))
                return;

            if (Settings.ActiveProfileId == profileId)
                return;

            Settings.ActiveProfileId = profileId;
            WriteJsonAtomic(_settingsPath, Settings);
            LoadActiveProfileDataLocked();
        }
    }

    public ProfileInfo CreateProfile(string name, bool duplicateCurrent = false)
    {
        string cleanName = string.IsNullOrWhiteSpace(name) ? "New Profile" : name.Trim();
        var profile = new ProfileInfo
        {
            Id = Guid.NewGuid().ToString("N")[..10],
            Name = cleanName
        };

        lock (_ioLock)
        {
            string sourceId = Settings.ActiveProfileId;
            Settings.Profiles.Add(profile);
            Directory.CreateDirectory(GetProfileDir(profile.Id));

            if (duplicateCurrent)
            {
                string srcProfilePath = GetProfileFilePath(sourceId);
                if (File.Exists(srcProfilePath))
                {
                    File.Copy(srcProfilePath, GetProfileFilePath(profile.Id), overwrite: true);
                }

                string srcImages = GetProfileImagesDir(sourceId);
                string dstImages = GetProfileImagesDir(profile.Id);
                if (Directory.Exists(srcImages))
                {
                    Directory.CreateDirectory(dstImages);
                    foreach (string file in Directory.GetFiles(srcImages))
                    {
                        File.Copy(file, Path.Combine(dstImages, Path.GetFileName(file)), overwrite: true);
                    }
                }
            }
            else
            {
                WriteJsonAtomic(GetProfileFilePath(profile.Id), new ProfileData());
            }

            WriteJsonAtomic(_settingsPath, Settings);
        }

        return profile;
    }

    public void RenameProfile(string profileId, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
            return;

        lock (_ioLock)
        {
            ProfileInfo? profile = Settings.Profiles.FirstOrDefault(p => p.Id == profileId);
            if (profile is null)
                return;

            profile.Name = newName.Trim();
            WriteJsonAtomic(_settingsPath, Settings);
        }
    }

    public bool DeleteProfile(string profileId)
    {
        lock (_ioLock)
        {
            if (Settings.Profiles.Count <= 1)
                return false;

            int removed = Settings.Profiles.RemoveAll(p => p.Id == profileId);
            if (removed == 0)
                return false;

            if (Settings.ActiveProfileId == profileId)
            {
                Settings.ActiveProfileId = Settings.Profiles[0].Id;
                LoadActiveProfileDataLocked();
            }

            WriteJsonAtomic(_settingsPath, Settings);

            try
            {
                string dir = GetProfileDir(profileId);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // Ignore file lock cleanup issues
            }

            return true;
        }
    }

    public void ExportProfile(string profileId, string zipOutputPath)
    {
        lock (_ioLock)
        {
            ProfileInfo? profile = Settings.Profiles.FirstOrDefault(p => p.Id == profileId);
            if (profile is null)
                throw new InvalidOperationException("Profile not found.");

            if (File.Exists(zipOutputPath))
                File.Delete(zipOutputPath);

            using var archive = ZipFile.Open(zipOutputPath, ZipArchiveMode.Create);

            // 1. Write manifest.json
            var manifest = new ProfileExportManifest
            {
                ProfileName = profile.Name,
                ExportedAtUtc = DateTime.UtcNow
            };
            ZipArchiveEntry manifestEntry = archive.CreateEntry("manifest.json");
            using (var writer = new StreamWriter(manifestEntry.Open()))
            {
                writer.Write(JsonSerializer.Serialize(manifest, JsonOptions));
            }

            // 2. Write profile.json
            string profilePath = GetProfileFilePath(profileId);
            if (File.Exists(profilePath))
            {
                archive.CreateEntryFromFile(profilePath, "profile.json", CompressionLevel.Optimal);
            }

            // 3. Write images/*
            string imagesDir = GetProfileImagesDir(profileId);
            if (Directory.Exists(imagesDir))
            {
                foreach (string imgFile in Directory.GetFiles(imagesDir))
                {
                    string entryName = "images/" + Path.GetFileName(imgFile);
                    archive.CreateEntryFromFile(imgFile, entryName, CompressionLevel.Optimal);
                }
            }
        }
    }

    public ProfileInfo ImportProfile(string zipInputPath)
    {
        lock (_ioLock)
        {
            using var archive = ZipFile.OpenRead(zipInputPath);

            string profileName = Path.GetFileNameWithoutExtension(zipInputPath);
            ZipArchiveEntry? manifestEntry = archive.GetEntry("manifest.json");
            if (manifestEntry is not null)
            {
                using var reader = new StreamReader(manifestEntry.Open());
                ProfileExportManifest? manifest = JsonSerializer.Deserialize<ProfileExportManifest>(reader.ReadToEnd(), JsonOptions);
                if (!string.IsNullOrWhiteSpace(manifest?.ProfileName))
                {
                    profileName = manifest.ProfileName;
                }
            }

            // Ensure unique display name if duplicate exists
            string baseName = profileName;
            int suffix = 2;
            while (Settings.Profiles.Any(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase)))
            {
                profileName = $"{baseName} ({suffix++})";
            }

            var profile = new ProfileInfo
            {
                Id = Guid.NewGuid().ToString("N")[..10],
                Name = profileName
            };

            string profileDir = GetProfileDir(profile.Id);
            string imagesDir = GetProfileImagesDir(profile.Id);
            Directory.CreateDirectory(profileDir);
            Directory.CreateDirectory(imagesDir);

            ZipArchiveEntry? dataEntry = archive.GetEntry("profile.json");
            if (dataEntry is not null)
            {
                dataEntry.ExtractToFile(GetProfileFilePath(profile.Id), overwrite: true);
            }
            else
            {
                WriteJsonAtomic(GetProfileFilePath(profile.Id), new ProfileData());
            }

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith("images/", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(entry.Name))
                    continue;

                string safeFileName = Path.GetFileName(entry.Name);
                entry.ExtractToFile(Path.Combine(imagesDir, safeFileName), overwrite: true);
            }

            Settings.Profiles.Add(profile);
            Settings.ActiveProfileId = profile.Id;
            WriteJsonAtomic(_settingsPath, Settings);
            LoadActiveProfileDataLocked();

            return profile;
        }
    }

    public void SaveSettings(AppSettings updatedSettings)
    {
        lock (_ioLock)
        {
            bool profileChanged = Settings.ActiveProfileId != updatedSettings.ActiveProfileId;
            Settings = updatedSettings;
            EnsureValidProfilesLocked();
            WriteJsonAtomic(_settingsPath, Settings);

            if (profileChanged)
            {
                LoadActiveProfileDataLocked();
            }
        }

        ApplyStartupRegistration(updatedSettings.StartWithWindows);
    }

    public bool IsStartupRegistered()
    {
        if (NativeMethods.IsPackagedApp())
        {
            try
            {
                StartupTaskState state = Task.Run(async () =>
                {
                    StartupTask task = await StartupTask.GetAsync(MsixStartupTaskId);
                    return task.State;
                }).GetAwaiter().GetResult();

                return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }
            catch
            {
                return false;
            }
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryKeyPath, false);
            return key?.GetValue(AppRegistryValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public void ApplyStartupRegistration(bool enable)
    {
        if (NativeMethods.IsPackagedApp())
        {
            try
            {
                StartupTaskState state = Task.Run(async () =>
                {
                    StartupTask task = await StartupTask.GetAsync(MsixStartupTaskId);
                    if (enable)
                    {
                        return await task.RequestEnableAsync();
                    }

                    task.Disable();
                    return task.State;
                }).GetAwaiter().GetResult();

                bool actualEnabled = state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
                lock (_ioLock)
                {
                    Settings.StartWithWindows = actualEnabled;
                }
            }
            catch
            {
                // Ignore startup task access issues gracefully
            }

            return;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryKeyPath, writable: true);
            if (key is null)
                return;

            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppRegistryValueName, $"\"{exePath}\" --minimized");
                }
            }
            else
            {
                key.DeleteValue(AppRegistryValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore registry access issues gracefully
        }
    }

    private void LoadSettings()
    {
        lock (_ioLock)
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath);
                    AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (loaded is not null)
                    {
                        Settings = loaded;
                    }
                }
            }
            catch
            {
                Settings = new AppSettings();
            }

            EnsureValidProfilesLocked();
            Settings.StartWithWindows = IsStartupRegistered();
            // Always start monitoring active on app launch so a forgotten Pause doesn't silently stop captures
            Settings.IsPaused = false;
        }
    }

    private void EnsureValidProfilesLocked()
    {
        if (Settings.Profiles is null || Settings.Profiles.Count == 0)
        {
            Settings.Profiles = [new ProfileInfo { Id = "default", Name = "Default" }];
        }

        if (Settings.Profiles.All(p => p.Id != Settings.ActiveProfileId))
        {
            Settings.ActiveProfileId = Settings.Profiles[0].Id;
        }
    }

    private void MigrateLegacyHistoryIfNeeded()
    {
        string legacyPath = Path.Combine(_dataDir, "history.json");
        string defaultProfilePath = GetProfileFilePath("default");

        if (!File.Exists(legacyPath) || File.Exists(defaultProfilePath))
            return;

        try
        {
            string json = File.ReadAllText(legacyPath);
            List<ClipItem>? legacyItems = JsonSerializer.Deserialize<List<ClipItem>>(json, JsonOptions);
            if (legacyItems is { Count: > 0 })
            {
                Directory.CreateDirectory(GetProfileDir("default"));
                WriteJsonAtomic(defaultProfilePath, new ProfileData { Items = legacyItems });
            }
            File.Delete(legacyPath);
        }
        catch
        {
            // Ignore migration errors
        }
    }

    private void LoadActiveProfileData()
    {
        lock (_ioLock)
        {
            LoadActiveProfileDataLocked();
        }
    }

    private void LoadActiveProfileDataLocked()
    {
        string profilePath = GetProfileFilePath(Settings.ActiveProfileId);
        Directory.CreateDirectory(GetProfileDir(Settings.ActiveProfileId));

        try
        {
            if (File.Exists(profilePath))
            {
                string json = File.ReadAllText(profilePath);
                _activeData = JsonSerializer.Deserialize<ProfileData>(json, JsonOptions) ?? new ProfileData();
            }
            else
            {
                _activeData = new ProfileData();
            }
        }
        catch
        {
            _activeData = new ProfileData();
        }

        _activeData.Items ??= [];
        _activeData.Shortcuts ??= [];
        ActiveClipId = _activeData.Items.FirstOrDefault(i => !i.IsPinned)?.Id;
    }

    private void SaveActiveProfileDataLocked()
    {
        string dir = GetProfileDir(Settings.ActiveProfileId);
        Directory.CreateDirectory(dir);
        WriteJsonAtomic(GetProfileFilePath(Settings.ActiveProfileId), _activeData);
    }

    private void TryDeleteImageLocked(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return;

        try
        {
            string path = Path.Combine(GetProfileImagesDir(Settings.ActiveProfileId), fileName);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore image cleanup errors
        }
    }

    private static bool AreSameContent(ClipItem a, ClipItem b)
    {
        if (a.Type != b.Type)
            return false;

        return a.Type switch
        {
            ClipItemType.Text => string.Equals(a.TextContent, b.TextContent, StringComparison.Ordinal),
            ClipItemType.Files => a.FilePaths is not null && b.FilePaths is not null &&
                                  a.FilePaths.SequenceEqual(b.FilePaths, StringComparer.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static void WriteJsonAtomic<T>(string path, T payload)
    {
        string tempPath = path + ".tmp";
        string json = JsonSerializer.Serialize(payload, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }
}
