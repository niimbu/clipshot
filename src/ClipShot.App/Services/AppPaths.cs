using System.IO;

namespace ClipShot.Services;

/// <summary>
/// AppData / LocalAppData roots. Migrates once from the legacy ClipShot folders
/// so settings and logs survive the VelvetShot rename.
/// </summary>
internal static class AppPaths
{
    public const string ProductName = "VelvetShot";
    public const string LegacyProductName = "ClipShot";
    public const string ExecutableFileName = "VelvetShot.exe";
    public const string LegacyExecutableFileName = "ClipShot.exe";

    /// <summary>GitHub owner/repo that hosts releases (repo name may differ from product name).</summary>
    public const string GitHubRepo = "niimbu/clipshot";

    public static string RoamingDataDirectory
    {
        get
        {
            var current = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                ProductName);
            MigrateDirectoryIfNeeded(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyProductName),
                current);
            return current;
        }
    }

    public static string LocalInstallDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            ProductName);

    /// <summary>
    /// Default folder for local recordings: the user's Videos folder, under VelvetShot.
    /// </summary>
    public static string DefaultRecordingsDirectory
    {
        get
        {
            var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrWhiteSpace(videos))
                videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
            return Path.Combine(videos, ProductName);
        }
    }

    /// <summary>
    /// Screenshot saves currently have no dedicated folder. Save dialogs open in the
    /// last folder Windows remembers (or the process folder). Settings shows this
    /// label until the user chooses a folder.
    /// </summary>
    public const string DefaultScreenshotsFolderLabel =
        "Default — Save dialog uses the last folder Windows remembers";

    private static void MigrateDirectoryIfNeeded(string legacy, string current)
    {
        try
        {
            if (Directory.Exists(current) || !Directory.Exists(legacy))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(current)!);
            Directory.Move(legacy, current);
        }
        catch
        {
            // If move fails (in use), fall through — Load/Save create the new folder.
            try
            {
                if (!Directory.Exists(current))
                    Directory.CreateDirectory(current);
                foreach (var file in Directory.EnumerateFiles(legacy))
                {
                    var dest = Path.Combine(current, Path.GetFileName(file));
                    if (!File.Exists(dest))
                        File.Copy(file, dest);
                }
            }
            catch
            {
                // Best-effort only.
            }
        }
    }
}
