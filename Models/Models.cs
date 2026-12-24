using System.Text.Json.Serialization;

namespace SmartClip.Models;

public enum ClipItemType
{
    Text = 0,
    Image = 1,
    Files = 2,
    Unknown = 3
}

public enum PopupTheme
{
    ClassicLight = 0,
    ModernDark = 1,
    ClassicDark = 2,
    ModernLight = 3
}

public sealed class ProfileExportManifest
{
    public string ProfileName { get; set; } = "Imported Profile";
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public int FormatVersion { get; set; } = 1;
}

public enum PopupPosition
{
    NearCursor = 0,
    CenterScreen = 1,
    BottomRightTray = 2
}

public sealed class ClipItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ClipItemType Type { get; set; } = ClipItemType.Text;
    public string TextContent { get; set; } = string.Empty;
    public string? ImageFileName { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public int ImageBitsPerPixel { get; set; }
    public List<string>? FilePaths { get; set; }
    public string Preview { get; set; } = string.Empty;
    public string? SourceProcessName { get; set; }
    public string? SourceProcessPath { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; }
    public string? Alias { get; set; }

    [JsonIgnore]
    public string DisplayText => !string.IsNullOrWhiteSpace(Alias) ? Alias! : Preview;

    public static string BuildPreview(string text, int maxLength = 120)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        Span<char> buffer = stackalloc char[Math.Min(text.Length, maxLength + 1)];
        int outIdx = 0;
        bool prevWasSpace = false;

        foreach (char c in text)
        {
            char normalized = (c == '\r' || c == '\n' || c == '\t') ? ' ' : c;
            if (normalized == ' ')
            {
                if (outIdx == 0 || prevWasSpace)
                    continue;
                prevWasSpace = true;
            }
            else
            {
                prevWasSpace = false;
            }

            if (outIdx >= maxLength)
            {
                return new string(buffer[..maxLength]).TrimEnd() + "…";
            }

            buffer[outIdx++] = normalized;
        }

        return new string(buffer[..outIdx]).TrimEnd();
    }

    public static string BuildFilesPreview(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return "(Empty file list)";

        string firstName = Path.GetFileName(paths[0]);
        if (string.IsNullOrWhiteSpace(firstName))
            firstName = paths[0];

        return paths.Count == 1
            ? firstName
            : $"{paths.Count} files: {firstName}, …";
    }
}

public sealed class AppShortcut
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
}

public sealed class ProfileInfo
{
    public string Id { get; set; } = "default";
    public string Name { get; set; } = "Default";

    public override string ToString() => Name;
}

public sealed class ProfileData
{
    public List<ClipItem> Items { get; set; } = [];
    public List<AppShortcut> Shortcuts { get; set; } = [];
}

public sealed class AppSettings
{
    public int MaxHistoryItems { get; set; } = 50;
    public int MaxItemSizeBytes { get; set; } = 512 * 1024;       // 512 KB for text
    public int MaxImageSizeBytes { get; set; } = 10 * 1024 * 1024; // 10 MB for PNG images
    public uint HotkeyModifiers { get; set; } = 0x0001;            // MOD_ALT
    public int HotkeyKey { get; set; } = (int)Keys.Z;              // Alt+Z
    public PopupTheme Theme { get; set; } = PopupTheme.ClassicLight;
    public PopupPosition PopupPosition { get; set; } = PopupPosition.NearCursor;
    public bool AutoPaste { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool IsPaused { get; set; } = false;
    public string ActiveProfileId { get; set; } = "default";
    public List<ProfileInfo> Profiles { get; set; } = [new ProfileInfo { Id = "default", Name = "Default" }];

    public string FormatHotkey()
    {
        var parts = new List<string>(4);
        if ((HotkeyModifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((HotkeyModifiers & 0x0001) != 0) parts.Add("Alt");
        if ((HotkeyModifiers & 0x0004) != 0) parts.Add("Shift");
        if ((HotkeyModifiers & 0x0008) != 0) parts.Add("Win");
        parts.Add(((Keys)HotkeyKey).ToString());
        return string.Join("+", parts);
    }

    public AppSettings Clone() => new()
    {
        MaxHistoryItems = MaxHistoryItems,
        MaxItemSizeBytes = MaxItemSizeBytes,
        MaxImageSizeBytes = MaxImageSizeBytes,
        HotkeyModifiers = HotkeyModifiers,
        HotkeyKey = HotkeyKey,
        Theme = Theme,
        PopupPosition = PopupPosition,
        AutoPaste = AutoPaste,
        StartWithWindows = StartWithWindows,
        IsPaused = IsPaused,
        ActiveProfileId = ActiveProfileId,
        Profiles = Profiles.Select(p => new ProfileInfo { Id = p.Id, Name = p.Name }).ToList()
    };
}
