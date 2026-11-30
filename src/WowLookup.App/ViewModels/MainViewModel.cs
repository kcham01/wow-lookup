using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Threading;
using WowLookup.App.Maps;
using WowLookup.Core;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>What the main area is showing.</summary>
public enum ViewMode
{
    Section,
    Results,
    Page,
}

public sealed class MainViewModel : ObservableObject
{
    /// <summary>How long to wait after the last key press before searching, so fast typing stays smooth.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(60);

    private const int MaxHistory = 200;

    private readonly LookupDatabase _database;
    private readonly DispatcherTimer _searchTimer;
    private readonly List<PageLink> _history = new();
    private int _historyIndex = -1;
    private CancellationTokenSource? _searchCancel;

    private string _searchText = string.Empty;
    private string? _selectedSection;
    private string _statusText = string.Empty;
    private string _resultSummary = string.Empty;
    private bool _hasData;
    private ViewMode _mode = ViewMode.Section;
    private PageViewModel? _currentPage;
    private IReadOnlyList<ResultRow> _sectionList = Array.Empty<ResultRow>();
    private string _sectionIntro = string.Empty;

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

        OpenCommand = new RelayCommand<PageLink>(link => Open(link));
        BackCommand = new RelayCommand(GoBack, () => CanGoBack);
        ForwardCommand = new RelayCommand(GoForward, () => CanGoForward);

        Import = new DataImportViewModel(database, databasePath, OnDataImported);

        _maps = new MapLibrary(Path.Combine(AppPaths.DataFolder, "Maps"));
        Map = new MapPanelViewModel(_maps);
        ShowOnMapCommand = new RelayCommand<PageRowLine>(line =>
        {
            if (line is not null && CurrentPage is not null) Map.Show(CurrentPage, line);
        });
        RefreshMapsText();

        SelectedSection = Sections[0];
        RefreshStatus();
    }

    private readonly MapLibrary _maps;
    private string _mapsText = string.Empty;

    /// <summary>The map beside a page.</summary>
    public MapPanelViewModel Map { get; }

    /// <summary>Show a place from the page on the map.</summary>
    public RelayCommand<PageRowLine> ShowOnMapCommand { get; }

    /// <summary>How many zone maps are saved for offline use.</summary>
    public string MapsText
    {
        get => _mapsText;
        private set => SetProperty(ref _mapsText, value);
    }

    private void RefreshMapsText()
    {
        var saved = _maps.SavedCount;
        var total = _maps.TotalCount;
        MapsText = saved >= total
            ? $"Zone maps: all {total} saved for offline use."
            : $"Zone maps: {saved} of {total} saved. The rest download from Warcraft Wiki while you're online, once each.";
    }

    /// <summary>Download the zone maps not saved yet, in the background.</summary>
    public async Task DownloadMapsAsync()
    {
        if (_maps.SavedCount >= _maps.TotalCount) return;
        await _maps.DownloadMissingAsync(new Progress<string>(text => MapsText = text));
        RefreshMapsText();
    }

    /// <summary>Finding and importing ForeverDB.</summary>
    public DataImportViewModel Import { get; }

    /// <summary>Credit ForeverDB's licence asks for wherever its data is shown.</summary>
    public string DataCredit => WowLookup.Core.ForeverDb.ForeverDbFolder.Credit;

    public string DatabasePath { get; }

    public RelayCommand<PageLink> OpenCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand ForwardCommand { get; }

    /// <summary>The sidebar.</summary>
    public IReadOnlyList<string> Sections { get; } = new[]
    {
        "Home", "Zones", "Dungeons and raids", "Classes", "Items", "NPCs",
        "Quests", "Professions", "Factions", "Legacy", "Spells",
    };

    public ObservableCollection<ResultRow> Results { get; }

    public ICollectionView ResultsView { get; }

    // ---------------------------------------------------------------- what is showing

    public ViewMode Mode
    {
        get => _mode;
        private set
        {
            if (!SetProperty(ref _mode, value)) return;
            OnPropertyChanged(nameof(IsSectionView));
            OnPropertyChanged(nameof(IsResultsView));
            OnPropertyChanged(nameof(IsPageView));
        }
    }

    public bool IsSectionView => Mode == ViewMode.Section;
    public bool IsResultsView => Mode == ViewMode.Results;
    public bool IsPageView => Mode == ViewMode.Page;

    public PageViewModel? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    /// <summary>The list for sidebar sections that have one (all zones, all dungeons and raids).</summary>
    public IReadOnlyList<ResultRow> SectionList
    {
        get => _sectionList;
        private set
        {
            if (SetProperty(ref _sectionList, value)) OnPropertyChanged(nameof(HasSectionList));
        }
    }

    public bool HasSectionList => SectionList.Count > 0;

    public string SectionIntro
    {
        get => _sectionIntro;
        private set => SetProperty(ref _sectionIntro, value);
    }

    public bool IsHome => SelectedSection == "Home";

    // ---------------------------------------------------------------- search

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasQuery));
            _leftPageByBack = false;
            _searchTimer.Stop();
            if (HasQuery)
            {
                Mode = ViewMode.Results;
                _searchTimer.Start();
            }
            else
            {
                _searchCancel?.Cancel();
                Results.Clear();
                ResultSummary = string.Empty;
                Mode = CurrentPage is not null ? ViewMode.Page : ViewMode.Section;
            }
        }
    }

    public bool HasQuery => !string.IsNullOrWhiteSpace(_searchText);

    /// <summary>Show the results again, e.g. when the search box is clicked while a page is open.</summary>
    public void ShowResults()
    {
        if (HasQuery) Mode = ViewMode.Results;
    }

    public void ClearSearch() => SearchText = string.Empty;

    public string? SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (!SetProperty(ref _selectedSection, value)) return;
            OnPropertyChanged(nameof(IsHome));
            LoadSection();
            if (!HasQuery) Mode = ViewMode.Section;
            else if (Mode == ViewMode.Page) Mode = ViewMode.Section;
        }
    }

    /// <summary>Called when a sidebar item is clicked, even if it's already selected.</summary>
    public void ShowSection()
    {
        _leftPageByBack = false;
        Mode = ViewMode.Section;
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

    public void RefreshStatus()
    {
        var counts = _database.CountByKind();
        var total = counts.Values.Sum();
        HasData = total > 0;
        StatusText = HasData
            ? string.Join("  ·  ", counts.OrderBy(c => c.Key.SortOrder()).Select(c => $"{c.Value:N0} {c.Key.GroupLabel().ToLowerInvariant()}"))
            : "No game data yet";
    }

    private void OnDataImported()
    {
        RefreshStatus();
        LoadSection();
        if (HasQuery) _ = RunSearchAsync(_searchText);
        if (CurrentPage is not null) ShowPage(CurrentPage.Link, addToHistory: false);
    }

    private void LoadSection()
    {
        EntityKind? kind = SelectedSection switch
        {
            "Zones" => EntityKind.Zone,
            "Dungeons and raids" => EntityKind.Instance,
            _ => null,
        };
        var intro = SelectedSection switch
        {
            "Zones" => "Pick a zone to see its quests, rare spawns, dungeons and quest hubs.",
            "Dungeons and raids" => "Pick a dungeon or raid to see its bosses, their loot and its quests.",
            "Home" => string.Empty,
            _ => "This section's own lists come in a later update. Search finds everything in it already.",
        };
        SectionIntro = intro;
        SectionList = kind is { } k ? _database.ListByKind(k).Select(r => new ResultRow(r)).ToList() : Array.Empty<ResultRow>();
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
            1 => "1 result. Press Enter to open it.",
            _ => $"{results.Count:N0} results",
        };
    }

    // ---------------------------------------------------------------- pages and history

    // History works like a browser's. The results or section you opened a page from sit just before the first page:
    // Back from the first page returns there, and Forward from there returns to the page.
    private bool _leftPageByBack;

    public bool CanGoBack => Mode == ViewMode.Page || (!_leftPageByBack && _historyIndex >= 0);
    public bool CanGoForward => Mode == ViewMode.Page ? _historyIndex < _history.Count - 1 : _leftPageByBack && _historyIndex >= 0;

    /// <summary>Open a page and add it to the back/forward history.</summary>
    public void Open(PageLink? link)
    {
        if (link is null) return;
        ShowPage(link, addToHistory: true);
    }

    private void ShowPage(PageLink link, bool addToHistory)
    {
        var page = _database.GetPage(link.Kind, link.Id);
        if (page is null) return;

        if (addToHistory)
        {
            if (_historyIndex >= 0 && _history[_historyIndex] == link) { /* already here */ }
            else
            {
                if (_historyIndex < _history.Count - 1) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
                _history.Add(link);
                if (_history.Count > MaxHistory) _history.RemoveAt(0);
                _historyIndex = _history.Count - 1;
            }
        }

        CurrentPage = new PageViewModel(page);
        Map.Close();
        _leftPageByBack = false;
        Mode = ViewMode.Page;
        PageOpened?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised after a page opens, so the window can scroll back to the top.</summary>
    public event EventHandler? PageOpened;

    public void GoBack()
    {
        if (Mode != ViewMode.Page)
        {
            // From results typed over a page: back to that page.
            if (CanGoBack) ShowPage(_history[_historyIndex], addToHistory: false);
            return;
        }
        if (_historyIndex > 0)
        {
            _historyIndex--;
            ShowPage(_history[_historyIndex], addToHistory: false);
            return;
        }
        // Back from the first page goes to the results (or the section) it was opened from.
        _leftPageByBack = true;
        Mode = HasQuery ? ViewMode.Results : ViewMode.Section;
    }

    public void GoForward()
    {
        if (!CanGoForward) return;
        if (Mode != ViewMode.Page)
        {
            ShowPage(_history[_historyIndex], addToHistory: false);
            return;
        }
        _historyIndex++;
        ShowPage(_history[_historyIndex], addToHistory: false);
    }

    /// <summary>Where the app keeps its database: next to the exe (see <see cref="AppPaths"/>).</summary>
    public static string DefaultDatabasePath() => AppPaths.DatabasePath;
}
