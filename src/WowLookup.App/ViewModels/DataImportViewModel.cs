using System.Globalization;
using System.Windows;
using WowLookup.Core;
using WowLookup.Core.ForeverDb;

namespace WowLookup.App.ViewModels;

/// <summary>
/// Keeps the app's database in step with the ForeverDB addon on this PC: finds the addon, imports it,
/// and imports again whenever the CurseForge app has updated it.
/// </summary>
public sealed class DataImportViewModel : ObservableObject
{
    private const string FolderKey = "foreverdb_folder";
    private const string VersionKey = "foreverdb_version";
    private const string BuildKey = "foreverdb_game_build";
    private const string AddonKey = "foreverdb_addon_version";
    private const string ImportedAtKey = "foreverdb_imported_at";
    private const string WarningsKey = "foreverdb_warnings";
    private const string ChecksKey = "foreverdb_checks";
    private const string FormatKey = "import_format";

    /// <summary>Raise this whenever the importer changes what it stores, so existing databases are imported again.</summary>
    private const string ImportFormat = "6";

    private readonly LookupDatabase _database;
    private readonly Action _onImported;

    private bool _isBusy;
    private bool _needsFolder;
    private string _busyText = string.Empty;
    private string _infoText = string.Empty;
    private string _problemText = string.Empty;
    private string _checksText = string.Empty;

    public DataImportViewModel(LookupDatabase database, string databasePath, Action onImported)
    {
        _database = database;
        DatabasePath = databasePath;
        _onImported = onImported;
        ImportAgainCommand = new RelayCommand(() => _ = ImportAsync(force: true), () => !IsBusy && CurrentFolder() is not null);
        ChooseFolderCommand = new RelayCommand(ChooseFolder, () => !IsBusy);
        RefreshInfo();
    }

    /// <summary>What the import checked and decided (e.g. recipes it labelled), so nothing is dropped silently.</summary>
    public string ChecksText
    {
        get => _checksText;
        private set => SetProperty(ref _checksText, value);
    }

    /// <summary>Where the app's own database file is.</summary>
    public string DatabasePath { get; }

    /// <summary>Where the app keeps its data, in words.</summary>
    public string StorageText => AppPaths.IsPortable
        ? $"The app is portable: everything it keeps is in the \"{AppPaths.DataFolderName}\" folder next to WowLookup.exe ({AppPaths.DataFolder}). Move or copy the two together."
        : $"WowLookup.exe's folder can't be written to, so its data is in {AppPaths.DataFolder}. Put the exe in a folder you can write to (Documents, Desktop, a USB stick) to keep everything together.";

    public RelayCommand ImportAgainCommand { get; }
    public RelayCommand ChooseFolderCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>True when ForeverDB couldn't be found and the user needs to point to it.</summary>
    public bool NeedsFolder
    {
        get => _needsFolder;
        private set => SetProperty(ref _needsFolder, value);
    }

    public string BusyText
    {
        get => _busyText;
        private set => SetProperty(ref _busyText, value);
    }

    /// <summary>Which ForeverDB data is loaded, for the Home page.</summary>
    public string InfoText
    {
        get => _infoText;
        private set => SetProperty(ref _infoText, value);
    }

    /// <summary>Anything that went wrong or was skipped during the last import.</summary>
    public string ProblemText
    {
        get => _problemText;
        private set
        {
            if (SetProperty(ref _problemText, value)) OnPropertyChanged(nameof(HasProblem));
        }
    }

    public bool HasProblem => ProblemText.Length > 0;

    /// <summary>
    /// Called when the window opens: import if there's no data yet, or if ForeverDB has new data since last time.
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        var folder = await Task.Run(() => ForeverDbFolder.Resolve(_database.GetMeta(FolderKey)) ?? ForeverDbFolder.FindInstalled());
        if (folder is null)
        {
            NeedsFolder = _database.CountEntities() == 0;
            if (NeedsFolder)
                ProblemText = "ForeverDB wasn't found in your World of Warcraft folder. Install it with the CurseForge app, or choose its folder.";
            return;
        }

        _database.SetMeta(FolderKey, folder);
        await ImportAsync(force: false);
    }

    private string? CurrentFolder() => ForeverDbFolder.Resolve(_database.GetMeta(FolderKey));

    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose the ForeverDB folder (Interface\\AddOns\\ForeverDB in your WoW Forever folder)",
        };
        if (dialog.ShowDialog() != true) return;

        var folder = ForeverDbFolder.Resolve(dialog.FolderName);
        if (folder is null)
        {
            MessageBox.Show(
                "That folder doesn't contain ForeverDB. Pick the ForeverDB folder itself, or the AddOns folder it's in.",
                "WoW Lookup", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _database.SetMeta(FolderKey, folder);
        NeedsFolder = false;
        _ = ImportAsync(force: true);
    }

    private async Task ImportAsync(bool force)
    {
        if (IsBusy) return;
        var folder = CurrentFolder();
        if (folder is null)
        {
            NeedsFolder = true;
            ProblemText = "The ForeverDB folder has moved or been removed. Choose its folder again.";
            return;
        }

        IsBusy = true;
        ProblemText = string.Empty;
        BusyText = "Checking ForeverDB…";
        var progress = new Progress<string>(text => BusyText = text);

        try
        {
            var imported = await Task.Run(() =>
            {
                var info = ForeverDbFolder.ReadInfo(folder);
                var upToDate = info.DataVersion == _database.GetMeta(VersionKey)
                    && _database.GetMeta(FormatKey) == ImportFormat
                    && _database.CountEntities() > 0;
                if (upToDate && !force) return (ImportResult?)null;

                var result = ForeverDbImporter.Import(folder, progress);
                ((IProgress<string>)progress).Report("Saving to the database…");
                _database.ReplaceAllEntities(result.Records, result.Pages);
                _database.SetMeta(FormatKey, ImportFormat);
                _database.SetMeta(VersionKey, result.Info.DataVersion);
                _database.SetMeta(BuildKey, result.Info.GameBuild);
                _database.SetMeta(AddonKey, result.Info.AddonVersion);
                _database.SetMeta(ImportedAtKey, DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture));
                _database.SetMeta(WarningsKey, string.Join("\n", result.Warnings));
                _database.SetMeta(ChecksKey, string.Join("\n", result.Checks));
                return result;
            });

            if (imported is not null) _onImported();
        }
        catch (Exception ex)
        {
            // The old data is kept: the database write is one transaction.
            ProblemText = "Importing ForeverDB failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
            RefreshInfo();
            CommandManager_Refresh();
        }
    }

    private void RefreshInfo()
    {
        var version = _database.GetMeta(VersionKey);
        if (version is null)
        {
            InfoText = string.Empty;
            return;
        }

        var parts = new List<string> { $"ForeverDB data {version}" };
        if (_database.GetMeta(BuildKey) is { } build) parts.Add($"game build {build}");
        if (_database.GetMeta(AddonKey) is { } addon) parts.Add($"addon {addon}");
        if (DateTimeOffset.TryParse(_database.GetMeta(ImportedAtKey), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            parts.Add($"imported {at.LocalDateTime:g}");
        InfoText = string.Join("  ·  ", parts);
        ChecksText = (_database.GetMeta(ChecksKey) ?? string.Empty).Replace("\n", "\n\n");

        var warnings = _database.GetMeta(WarningsKey);
        if (!string.IsNullOrWhiteSpace(warnings) && ProblemText.Length == 0)
            ProblemText = "Some data was skipped: " + warnings.Replace("\n", " ");
    }

    private static void CommandManager_Refresh() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();
}
