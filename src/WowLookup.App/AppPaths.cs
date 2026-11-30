using System.IO;

namespace WowLookup.App;

/// <summary>
/// Where the app keeps its things. It's portable: everything goes in a "WowLookup Data" folder next to WowLookup.exe,
/// so the exe and that folder can be copied anywhere (a USB stick, another PC) and nothing is installed.
/// Only when the exe's folder can't be written to (e.g. it was put in Program Files) does it use %LocalAppData%\WowLookup.
/// </summary>
public static class AppPaths
{
    public const string DataFolderName = "WowLookup Data";

    private static readonly Lazy<(string Folder, bool Portable)> Chosen = new(Choose);

    /// <summary>The folder holding the database.</summary>
    public static string DataFolder => Chosen.Value.Folder;

    /// <summary>True when the data sits next to the exe.</summary>
    public static bool IsPortable => Chosen.Value.Portable;

    public static string DatabasePath => Path.Combine(DataFolder, "lookup.db");

    private static (string, bool) Choose()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, DataFolderName);
        if (CanWrite(beside)) return (beside, true);
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WowLookup");
        Directory.CreateDirectory(local);
        return (local, false);
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, ".write-test-" + Environment.ProcessId);
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
