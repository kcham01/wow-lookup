using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Threading;
using WowLookup.Core;

namespace WowLookup.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    /// <summary>How long to wait after the last key press before searching, so fast typing stays smooth.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(60);

    private readonly LookupDatabase _database;
    private readonly DispatcherTimer _searchTimer;
    private CancellationTokenSource? _searchCancel;

    private string _searchText = string.Empty;
    private string? _selectedSection;
    private string _statusText = string.Empty;
    private string _resultSummary = string.Empty;
    private bool _hasData;

    public MainViewModel(LookupDatabase database, string databasePath)
    {
        _database = database;
        DatabasePath = databasePath;

        Results = new ObservableCollection<ResultRow>();
        ResultsView = CollectionViewSource.GetDefaultView(Results);
        ResultsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ResultRow.Group)));

        _searchTimer = new DispatcherTimer { Interval = SearchDelay };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            _ = RunSearchAsync(_searchText);
        };

        Import = new DataImportViewModel(database, databasePath, OnDataImported);

        SelectedSection = Sections[0];
        RefreshStatus();
    }

    /// <summary>Finding and importing ForeverDB.</summary>
    public DataImportViewModel Import { get; }

    /// <summary>Credit ForeverDB's licence asks for wherever its data is shown.</summary>
    public string DataCredit => WowLookup.Core.ForeverDb.ForeverDbFolder.Credit;

    private void OnDataImported()
    {
        RefreshStatus();
        if (HasQuery) _ = RunSearchAsync(_searchText);
    }

    public string DatabasePath { get; }

    /// <summary>The sidebar. Each section gets its own pages in later milestones.</summary>
    public IReadOnlyList<string> Sections { get; } = new[]
    {
        "Home", "Zones", "Dungeons and raids", "Classes", "Items", "NPCs",
        "Quests", "Professions", "Factions", "Legacy", "Spells",
    };

    public ObservableCollection<ResultRow> Results { get; }

    public ICollectionView ResultsView { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasQuery));
            _searchTimer.Stop();
            if (HasQuery)
            {
                _searchTimer.Start();
            }
            else
            {
                _searchCancel?.Cancel();
                Results.Clear();
                ResultSummary = string.Empty;
            }
        }
    }

    public bool HasQuery => !string.IsNullOrWhiteSpace(_searchText);

    public string? SelectedSection
    {
        get => _selectedSection;
        set => SetProperty(ref _selectedSection, value);
    }

    public bool HasData
    {
        get => _hasData;
        private set => SetProperty(ref _hasData, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string ResultSummary
    {
        get => _resultSummary;
        private set => SetProperty(ref _resultSummary, value);
    }

    public void ClearSearch() => SearchText = string.Empty;

    public void RefreshStatus()
    {
        var counts = _database.CountByKind();
        var total = counts.Values.Sum();
        HasData = total > 0;
        StatusText = HasData
            ? string.Join("  ·  ", counts.OrderBy(c => c.Key.SortOrder()).Select(c => $"{c.Value:N0} {c.Key.GroupLabel().ToLowerInvariant()}"))
            : "No game data yet";
    }

    private async Task RunSearchAsync(string query)
    {
        _searchCancel?.Cancel();
        var cancel = new CancellationTokenSource();
        _searchCancel = cancel;

        IReadOnlyList<SearchResult> results;
        try
        {
            results = await Task.Run(() => _database.Search(query, limit: 200, cancel.Token), cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // A newer search started while this one ran: drop these results.
        if (cancel.IsCancellationRequested || !ReferenceEquals(cancel, _searchCancel)) return;

        Results.Clear();
        foreach (var result in results) Results.Add(new ResultRow(result));

        ResultSummary = results.Count switch
        {
            0 when !HasData => "No game data imported yet, so there's nothing to search.",
            0 => $"Nothing found for “{query.Trim()}”.",
            1 => "1 result",
            _ => $"{results.Count:N0} results",
        };
    }

    /// <summary>Where the app keeps its database: %LocalAppData%\WowLookup\lookup.db.</summary>
    public static string DefaultDatabasePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WowLookup", "lookup.db");
}
