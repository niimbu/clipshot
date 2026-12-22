using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace ClipShot.Services;

internal sealed class HotkeySettings
{
    public string RegionKey { get; set; } = "PrintScreen";
    public int RegionModifiers { get; set; } = 0;
    public string FullScreenKey { get; set; } = "D1";
    public int FullScreenModifiers { get; set; } = 6;
    public string RecordKey { get; set; } = "R";
    public int RecordModifiers { get; set; } = 6;
    public string FullPageKey { get; set; } = "F";
    public int FullPageModifiers { get; set; } = 0;

    private static string SettingsPath => Path.Combine(AppPaths.RoamingDataDirectory, "settings.json");

    public static HotkeySettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new HotkeySettings();

            var settings = JsonSerializer.Deserialize<HotkeySettings>(File.ReadAllText(SettingsPath))
                           ?? new HotkeySettings();

            if (!Enum.TryParse<Key>(settings.RegionKey, out var regionKey) || regionKey == Key.None ||
                !Enum.TryParse<Key>(settings.FullScreenKey, out var fullScreenKey) || fullScreenKey == Key.None)
                return new HotkeySettings();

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
            if (!Enum.TryParse<Key>(settings.FullPageKey, out var fullPageKey) || fullPageKey == Key.None)
            {
                fullPageKey = Key.F;
                settings.FullPageModifiers = 0;
            }

            settings.FullPageKey = fullPageKey.ToString();
            settings.FullPageModifiers &= 0x0F;
            return settings;
        }
        catch
        {
            return new HotkeySettings();
        }
    }

    public void Save()
    {
        // Prefer AppSettings so dim opacity and other prefs are preserved.
        var settings = AppSettings.Load();
        settings.RegionKey = RegionKey;
        settings.RegionModifiers = RegionModifiers;
        settings.FullScreenKey = FullScreenKey;
        settings.FullScreenModifiers = FullScreenModifiers;
        settings.RecordKey = RecordKey;
        settings.RecordModifiers = RecordModifiers;
        settings.OverlayFullPageKey = FullPageKey;
        settings.OverlayFullPageModifiers = FullPageModifiers;
        settings.Save();
    }

    public HotkeySettings Copy() => new()
    {
        RegionKey = RegionKey,
        RegionModifiers = RegionModifiers,
        FullScreenKey = FullScreenKey,
        FullScreenModifiers = FullScreenModifiers,
        RecordKey = RecordKey,
        RecordModifiers = RecordModifiers,
        FullPageKey = FullPageKey,
        FullPageModifiers = FullPageModifiers
    };
}
