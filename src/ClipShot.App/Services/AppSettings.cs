using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace ClipShot.Services;

/// <summary>
/// Persisted VelvetShot preferences (shortcuts + capture overlay).
/// </summary>
internal sealed class AppSettings
{
    public string RegionKey { get; set; } = "PrintScreen";
    public int RegionModifiers { get; set; } = 0;
    public string FullScreenKey { get; set; } = "D1";
    public int FullScreenModifiers { get; set; } = 6;
    public string RecordKey { get; set; } = "R";
    public int RecordModifiers { get; set; } = 6;

    public string OverlayCancelKey { get; set; } = "Escape";
    public int OverlayCancelModifiers { get; set; } = 0;
    public string OverlayConstrainKey { get; set; } = "LeftShift";
    public string OverlayFullPageKey { get; set; } = "F";
    public int OverlayFullPageModifiers { get; set; } = 0;

    public string EditorCopyKey { get; set; } = "Space";
    public int EditorCopyModifiers { get; set; } = 0;
    public string EditorCloseKey { get; set; } = "Escape";
    public int EditorCloseModifiers { get; set; } = 0;
    public string EditorCancelTextKey { get; set; } = "Escape";
    public int EditorCancelTextModifiers { get; set; } = 0;
    public string EditorUndoKey { get; set; } = "Z";
    public int EditorUndoModifiers { get; set; } = 2;
    public string EditorRedoKey { get; set; } = "Y";
    public int EditorRedoModifiers { get; set; } = 2;
    public string EditorRedoAlternateKey { get; set; } = "Z";
    public int EditorRedoAlternateModifiers { get; set; } = 6;
    public string EditorDeleteKey { get; set; } = "Delete";
    public int EditorDeleteModifiers { get; set; } = 0;
    public string EditorConstrainKey { get; set; } = "LeftShift";

    public string UpdateCloseKey { get; set; } = "Escape";
    public int UpdateCloseModifiers { get; set; } = 0;

    /// <summary>
    /// Darkness of the region-selection dim, from 0 (clear) to 0.9 (very dark).
    /// </summary>
    public double RegionDimOpacity { get; set; } = 0.45;

    /// <summary>
    /// Step-marker style: 0=1,2,3 · 1=a,b,c · 2=1.1 · 3=1a.
    /// </summary>
    public int NumberingStyle { get; set; } = 0;

    /// <summary>
    /// Optional screenshot save folder. Empty keeps the current Save dialog location.
    /// </summary>
    public string? ScreenshotFolder { get; set; }

    /// <summary>
    /// Optional recording save folder. Empty keeps Videos\VelvetShot.
    /// </summary>
    public string? RecordingFolder { get; set; }

    private static string SettingsPath => Path.Combine(AppPaths.RoamingDataDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new AppSettings();

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath))
                           ?? new AppSettings();

            if (!Enum.TryParse<Key>(settings.RegionKey, out var regionKey) || regionKey == Key.None ||
                !Enum.TryParse<Key>(settings.FullScreenKey, out var fullScreenKey) || fullScreenKey == Key.None)
                return new AppSettings();

            if (!Enum.TryParse<Key>(settings.RecordKey, out var recordKey) || recordKey == Key.None)
            {
                recordKey = Key.R;
                settings.RecordModifiers = 6;
            }

            settings.RegionKey = regionKey.ToString();
            settings.FullScreenKey = fullScreenKey.ToString();
            settings.RecordKey = recordKey.ToString();
            settings.RegionModifiers &= 0x0F;
            settings.FullScreenModifiers &= 0x0F;
            settings.RecordModifiers &= 0x0F;
            settings.RegionDimOpacity = Math.Clamp(settings.RegionDimOpacity, 0, 0.9);
            settings.NumberingStyle = Math.Clamp(settings.NumberingStyle, 0, 3);
            settings.ScreenshotFolder = NormalizeFolder(settings.ScreenshotFolder);
            settings.RecordingFolder = NormalizeFolder(settings.RecordingFolder);
            AppShortcuts.Sanitize(settings);
            if (SameHotkey(settings.RecordKey, settings.RecordModifiers, settings.RegionKey, settings.RegionModifiers) ||
                SameHotkey(settings.RecordKey, settings.RecordModifiers, settings.FullScreenKey, settings.FullScreenModifiers))
            {
                settings.RecordKey = "R";
                settings.RecordModifiers = 6;
            }

            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        RegionDimOpacity = Math.Clamp(RegionDimOpacity, 0, 0.9);
        NumberingStyle = Math.Clamp(NumberingStyle, 0, 3);
        ScreenshotFolder = NormalizeFolder(ScreenshotFolder);
        RecordingFolder = NormalizeFolder(RecordingFolder);
        var directory = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }

    public AppSettings Copy() => new()
    {
        RegionKey = RegionKey,
        RegionModifiers = RegionModifiers,
        FullScreenKey = FullScreenKey,
        FullScreenModifiers = FullScreenModifiers,
        RecordKey = RecordKey,
        RecordModifiers = RecordModifiers,
        OverlayCancelKey = OverlayCancelKey,
        OverlayCancelModifiers = OverlayCancelModifiers,
        OverlayConstrainKey = OverlayConstrainKey,
        OverlayFullPageKey = OverlayFullPageKey,
        OverlayFullPageModifiers = OverlayFullPageModifiers,
        EditorCopyKey = EditorCopyKey,
        EditorCopyModifiers = EditorCopyModifiers,
        EditorCloseKey = EditorCloseKey,
        EditorCloseModifiers = EditorCloseModifiers,
        EditorCancelTextKey = EditorCancelTextKey,
        EditorCancelTextModifiers = EditorCancelTextModifiers,
        EditorUndoKey = EditorUndoKey,
        EditorUndoModifiers = EditorUndoModifiers,
        EditorRedoKey = EditorRedoKey,
        EditorRedoModifiers = EditorRedoModifiers,
        EditorRedoAlternateKey = EditorRedoAlternateKey,
        EditorRedoAlternateModifiers = EditorRedoAlternateModifiers,
        EditorDeleteKey = EditorDeleteKey,
        EditorDeleteModifiers = EditorDeleteModifiers,
        EditorConstrainKey = EditorConstrainKey,
        UpdateCloseKey = UpdateCloseKey,
        UpdateCloseModifiers = UpdateCloseModifiers,
        RegionDimOpacity = RegionDimOpacity,
        NumberingStyle = NumberingStyle,
        ScreenshotFolder = ScreenshotFolder,
        RecordingFolder = RecordingFolder
    };

    public string ResolveRecordingDirectory()
    {
        if (!string.IsNullOrWhiteSpace(RecordingFolder))
            return RecordingFolder;
        return AppPaths.DefaultRecordingsDirectory;
    }

    public string DescribeScreenshotFolder()
    {
        if (!string.IsNullOrWhiteSpace(ScreenshotFolder))
            return ScreenshotFolder;
        return AppPaths.DefaultScreenshotsFolderLabel;
    }

    public string DescribeRecordingFolder() => ResolveRecordingDirectory();

    public void ApplyScreenshotSaveDialog(Microsoft.Win32.FileDialog dialog)
    {
        if (string.IsNullOrWhiteSpace(ScreenshotFolder))
            return;

        try
        {
            if (Directory.Exists(ScreenshotFolder))
                dialog.InitialDirectory = ScreenshotFolder;
        }
        catch
        {
            // Leave the dialog on the current Windows location.
        }
    }

    private static string? NormalizeFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch
        {
            return null;
        }
    }

    public HotkeySettings AsHotkeys() => new()
    {
        RegionKey = RegionKey,
        RegionModifiers = RegionModifiers,
        FullScreenKey = FullScreenKey,
        FullScreenModifiers = FullScreenModifiers,
        RecordKey = RecordKey,
        RecordModifiers = RecordModifiers,
        FullPageKey = OverlayFullPageKey,
        FullPageModifiers = OverlayFullPageModifiers
    };

    private static bool SameHotkey(string leftKey, int leftModifiers, string rightKey, int rightModifiers) =>
        string.Equals(leftKey, rightKey, StringComparison.OrdinalIgnoreCase) &&
        leftModifiers == rightModifiers;
}
