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
    Home,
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
    private string _rail = HomeRail;
    private string _statusText = string.Empty;
    private string _resultSummary = string.Empty;
    private bool _hasData;
    private ViewMode _mode = ViewMode.Home;
    private PageViewModel? _currentPage;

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
        Images = new MapImages(_maps);
        Icons = new IconLibrary(Path.Combine(AppPaths.DataFolder, "Icons"));
        Map = new MapPanelViewModel(Images);
        HomeIcons = new HomeIconsVm(Icons);
        Settings = AppSettings.Load();
        Services = new PageServices { Maps = Images, Icons = Icons, Settings = Settings, LoadPage = link => _database.GetPage(link.Kind, link.Id) };
        ShowOnMapCommand = new RelayCommand<RowVm>(row =>
        {
            if (row is not null && CurrentPage is not null) Map.Show(CurrentPage, row);
        });
        ShowPageMapCommand = new RelayCommand<string>(group =>
        {
            if (CurrentPage is not null) Map.ShowPageMap(CurrentPage, group);
        });
        SetFactionCommand = new RelayCommand<string>(f => Faction = f ?? Faction);
        ClassChoices = new[] { new ClassChoiceVm(0, "All classes", null, Icons) }
            .Concat(GameClasses.Select(c => new ClassChoiceVm(c.Id, c.Name, "classicon_" + c.Name.ToLowerInvariant(), Icons)))
            .ToList();
        PickClassCommand = new RelayCommand<ClassChoiceVm>(c => { if (c is not null) SelectedClass = c; IsClassPickerOpen = false; });
        _selectedClass = ClassChoices.FirstOrDefault(c => c.Id == Settings.ClassId) ?? ClassChoices[0];
        GoHomeCommand = new RelayCommand(GoHome);
        BrowseCommand = new RelayCommand<string>(Browse);
        RefreshMapsText();
        RefreshStatus();
    }

    /// <summary>Zone map pictures shared by every page.</summary>
    public MapImages Images { get; }

    /// <summary>The game's icons, shared by every page.</summary>
    public IconLibrary Icons { get; }

    /// <summary>The pictures on the home page's cards.</summary>
    public HomeIconsVm HomeIcons { get; }

    /// <summary>Open the page's map large; the parameter names a group (a hub) to zoom to.</summary>
    public RelayCommand<string> ShowPageMapCommand { get; }

    /// <summary>The choices the app remembers.</summary>
    public AppSettings Settings { get; }

    /// <summary>What pages need from the app (pictures, the faction, other pages for tooltips).</summary>
    public PageServices Services { get; }

    /// <summary>"A" or "H": pages and search leave out what only the other faction can use.</summary>
    public string Faction
    {
        get => Settings.Faction;
        set
        {
            if (value is not ("A" or "H") || value == Settings.Faction) return;
            Settings.Faction = value;
            Settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAlliance));
            OnPropertyChanged(nameof(IsHorde));
            // Show what's open again for this faction.
            if (CurrentPage is not null) ShowPage(CurrentPage.Link, addToHistory: false, keepScroll: true);
            if (HasQuery) _ = RunSearchAsync(_searchText);
        }
    }

    /// <summary>The classes, by the game's class id (its bit in a class mask is 1 &lt;&lt; (id - 1)).</summary>
    private static readonly (int Id, string Name)[] GameClasses =
    {
        (1, "Warrior"), (2, "Paladin"), (3, "Hunter"), (4, "Rogue"), (5, "Priest"), (7, "Shaman"), (8, "Mage"), (9, "Warlock"), (11, "Druid"),
    };

    /// <summary>"All classes" and each class, for the switch beside the faction.</summary>
    public IReadOnlyList<ClassChoiceVm> ClassChoices { get; }
    private ClassChoiceVm _selectedClass;

    /// <summary>Your class: class quests and spells for the other classes are left out of pages. "All classes" shows them all.</summary>
    public ClassChoiceVm SelectedClass
    {
        get => _selectedClass;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedClass)) return;
            _selectedClass = value;
            Settings.ClassId = value.Id;
            Settings.Save();
            OnPropertyChanged();
            IsClassPickerOpen = false;
            if (CurrentPage is not null) ShowPage(CurrentPage.Link, addToHistory: false, keepScroll: true);
            if (HasQuery) _ = RunSearchAsync(_searchText);
        }
    }

    public RelayCommand<ClassChoiceVm> PickClassCommand { get; }

    private bool _isClassPickerOpen;
    public bool IsClassPickerOpen
    {
        get => _isClassPickerOpen;
        set => SetProperty(ref _isClassPickerOpen, value);
    }

    public bool IsAlliance => Faction == "A";
    public bool IsHorde => Faction == "H";
    public RelayCommand<string> SetFactionCommand { get; }
    public RelayCommand GoHomeCommand { get; }

    /// <summary>Open one of the lists to browse: "Zones", "Dungeons", "Classes" or "Professions".</summary>
    public RelayCommand<string> BrowseCommand { get; }

    public const string HomeRail = "Home", ZonesRail = "Zones", DungeonsRail = "Dungeons", RaidsRail = "Raids", ClassesRail = "Classes", ProfessionsRail = "Professions";

    /// <summary>Which rail button is lit: follows the page that's open.</summary>
    public string Rail
    {
        get => _rail;
        private set
        {
            if (!SetProperty(ref _rail, value)) return;
            OnPropertyChanged(nameof(IsHomeRail));
            OnPropertyChanged(nameof(IsZonesRail));
            OnPropertyChanged(nameof(IsDungeonsRail));
            OnPropertyChanged(nameof(IsRaidsRail));
            OnPropertyChanged(nameof(IsClassesRail));
            OnPropertyChanged(nameof(IsProfessionsRail));
        }
    }

    public bool IsHomeRail => Rail == HomeRail;
    public bool IsZonesRail => Rail == ZonesRail;
    public bool IsDungeonsRail => Rail == DungeonsRail;
    public bool IsRaidsRail => Rail == RaidsRail;
    public bool IsClassesRail => Rail == ClassesRail;
    public bool IsProfessionsRail => Rail == ProfessionsRail;

    private static int? DirectoryFor(string? rail) => rail switch
    {
        ZonesRail => WowLookup.Core.ForeverDb.ForeverDbImporter.ZonesDirectory,
        DungeonsRail => WowLookup.Core.ForeverDb.ForeverDbImporter.DungeonsDirectory,
        RaidsRail => WowLookup.Core.ForeverDb.ForeverDbImporter.RaidsDirectory,
        ClassesRail => WowLookup.Core.ForeverDb.ForeverDbImporter.ClassesDirectory,
        ProfessionsRail => WowLookup.Core.ForeverDb.ForeverDbImporter.ProfessionsDirectory,
        _ => null,
    };

    private static string RailFor(PageLink link) => link.Kind switch
    {
        EntityKind.Directory when link.Id == 1 => ZonesRail,
        EntityKind.Directory when link.Id == 2 => DungeonsRail,
        EntityKind.Directory when link.Id == 3 => ClassesRail,
        EntityKind.Directory when link.Id == 4 => ProfessionsRail,
        EntityKind.Directory when link.Id == 5 => RaidsRail,
        EntityKind.Zone or EntityKind.Quest => ZonesRail,
        EntityKind.Instance => DungeonsRail,
        EntityKind.Class => ClassesRail,
        EntityKind.Profession => ProfessionsRail,
        EntityKind.Spell => string.Empty,
        _ => string.Empty,
    };

    public void Browse(string? rail)
    {
        if (DirectoryFor(rail) is not int id) return;
        _searchText = string.Empty;
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(HasQuery));
        Open(new PageLink(EntityKind.Directory, id));
    }

    public void GoHome()
    {
        _searchText = string.Empty;
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(HasQuery));
        _leftPageByBack = true;
        Map.Close();
        Mode = ViewMode.Home;
        Rail = HomeRail;
    }

    /// <summary>How many of each kind there are, for the home page's cards.</summary>
    public string ZonesCount => CountText(EntityKind.Zone, "zone");
    public string DungeonsCount => _dungeons == 1 ? "1 dungeon" : $"{_dungeons:N0} dungeons";
    public string RaidsCount => _raids == 1 ? "1 raid" : $"{_raids:N0} raids";
    private int _dungeons, _raids;
    public string ClassesCount => CountText(EntityKind.Class, "class", "classes");
    public string ProfessionsCount => CountText(EntityKind.Profession, "profession");

    private IReadOnlyDictionary<EntityKind, long> _counts = new Dictionary<EntityKind, long>();

    private string CountText(EntityKind kind, string one, string? many = null)
    {
        var n = _counts.GetValueOrDefault(kind);
        return n == 1 ? $"1 {one}" : $"{n:N0} {many ?? one + "s"}";
    }

    private readonly MapLibrary _maps;
    private string _mapsText = string.Empty;

    /// <summary>The map beside a page.</summary>
    public MapPanelViewModel Map { get; }

    /// <summary>Show a place from the page on the map.</summary>
    public RelayCommand<RowVm> ShowOnMapCommand { get; }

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

    public ObservableCollection<ResultRow> Results { get; }

    public ICollectionView ResultsView { get; }

    // ---------------------------------------------------------------- what is showing

    public ViewMode Mode
    {
        get => _mode;
        private set
        {
            if (!SetProperty(ref _mode, value)) return;
            OnPropertyChanged(nameof(IsHomeView));
            OnPropertyChanged(nameof(IsResultsView));
            OnPropertyChanged(nameof(IsPageView));
        }
    }

    public bool IsHomeView => Mode == ViewMode.Home;
    public bool IsResultsView => Mode == ViewMode.Results;
    public bool IsPageView => Mode == ViewMode.Page;

    public PageViewModel? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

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
                Mode = CurrentPage is not null && !_leftPageByBack ? ViewMode.Page : ViewMode.Home;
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
        _counts = counts;
        OnPropertyChanged(nameof(ZonesCount));
        var instances = _database.ListByKind(EntityKind.Instance);
        _raids = instances.Count(i => i.Subtitle?.StartsWith("Raid", StringComparison.Ordinal) == true);
        _dungeons = instances.Count - _raids;
        OnPropertyChanged(nameof(DungeonsCount));
        OnPropertyChanged(nameof(RaidsCount));
        OnPropertyChanged(nameof(ClassesCount));
        OnPropertyChanged(nameof(ProfessionsCount));
        var total = counts.Values.Sum();
        HasData = total > 0;
        StatusText = HasData
            ? string.Join("  ·  ", counts.OrderBy(c => c.Key.SortOrder()).Select(c => $"{c.Value:N0} {c.Key.GroupLabel().ToLowerInvariant()}"))
            : "No game data yet";
    }

    private void OnDataImported()
    {
        RefreshStatus();
        if (HasQuery) _ = RunSearchAsync(_searchText);
        if (CurrentPage is not null) ShowPage(CurrentPage.Link, addToHistory: false);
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

        // What only the other faction can use is left out (its subtitle names that faction).
        var other = Faction == "A" ? "Horde" : "Alliance";
        var shown = results.Where(r => r.Subtitle?.Split(" · ").Contains(other) != true).ToList();
        var hidden = results.Count - shown.Count;

        // With a class chosen, other classes' quests and spells are left out too (their subtitle lists the classes).
        var hiddenForClass = 0;
        if (SelectedClass.Id > 0)
        {
            var mine = SelectedClass.Name;
            var kept = shown.Where(r => r.Kind is not (EntityKind.Quest or EntityKind.Spell) || ForClass(r.Subtitle, mine)).ToList();
            hiddenForClass = shown.Count - kept.Count;
            shown = kept;
        }

        Results.Clear();
        foreach (var result in shown) Results.Add(new ResultRow(result, Icons, Services));

        var notes = new List<string>();
        if (hidden > 0) notes.Add($"{hidden:N0} {other}-only");
        if (hiddenForClass > 0) notes.Add($"{hiddenForClass:N0} for other classes");
        var hiddenText = notes.Count == 0 ? string.Empty : $" ({string.Join(" and ", notes)} left out; switch at the top to see them)";
        ResultSummary = shown.Count switch
        {
            0 when !HasData => "No game data imported yet, so there's nothing to search.",
            0 => $"Nothing found for “{query.Trim()}”.{hiddenText}",
            1 => $"1 result. Press Enter to open it.{hiddenText}",
            _ => $"{shown.Count:N0} results{hiddenText}",
        };
    }

    /// <summary>
    /// A quest or spell for everyone, or for this class: a subtitle part made only of class names ("Paladin, Warrior")
    /// says who it's for.
    /// </summary>
    private static bool ForClass(string? subtitle, string className)
    {
        if (subtitle is null) return true;
        foreach (var part in subtitle.Split(" · "))
        {
            var names = part.Split(", ");
            if (names.All(n => GameClasses.Any(c => c.Name == n))) return names.Contains(className);
        }
        return true;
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

    private void ShowPage(PageLink link, bool addToHistory, bool keepScroll = false)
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

        CurrentPage = new PageViewModel(page, Services.For(page));
        Map.Close();
        _leftPageByBack = false;
        Mode = ViewMode.Page;
        Rail = link.Kind == EntityKind.Instance && CurrentPage.Breadcrumb == "Raids" ? RaidsRail : RailFor(link);
        if (!keepScroll) PageOpened?.Invoke(this, EventArgs.Empty);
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
        // Back from the first page goes to the results (or home) it was opened from.
        _leftPageByBack = true;
        Mode = HasQuery ? ViewMode.Results : ViewMode.Home;
        if (!HasQuery) Rail = HomeRail;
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
