using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WowLookup.App.ViewModels;
using WowLookup.Core;

namespace WowLookup.App;

public partial class MainWindow : Window
{
    public static readonly RoutedCommand FocusSearchCommand = new(nameof(FocusSearchCommand), typeof(MainWindow));

    private readonly MainViewModel _viewModel;

    public MainWindow()
        : this(MainViewModel.DefaultDatabasePath(), checkForUpdates: true)
    {
    }

    /// <param name="checkForUpdates">Look for ForeverDB and import it when it changed (off when taking screenshots).</param>
    public MainWindow(string databasePath, bool checkForUpdates)
    {
        InitializeComponent();

        var database = LookupDatabase.OpenFile(databasePath);
        _viewModel = new MainViewModel(database, databasePath);
        DataContext = _viewModel;
        _viewModel.PageOpened += (_, _) => ScrollPageToTop();
        _viewModel.Map.Shown += (_, _) =>
        {
            SizeMapFrame();
            ResetMapView();
            Dispatcher.InvokeAsync(ScalePlaces, System.Windows.Threading.DispatcherPriority.Loaded);
        };
        MapView.SizeChanged += (_, _) => ScalePlaces();
        _viewModel.Map.FocusRequested += (_, box) => Dispatcher.InvokeAsync(() => ZoomTo(box), System.Windows.Threading.DispatcherPriority.Loaded);
        SizeChanged += (_, _) => SizeMapPanel();
        Loaded += (_, _) => SizeMapPanel();

        Loaded += async (_, _) =>
        {
            SearchBox.Focus();
            if (!checkForUpdates) return;
            _ = _viewModel.DownloadMapsAsync();
            await _viewModel.Import.CheckForUpdatesAsync();
        };
    }

    public MainViewModel ViewModel => _viewModel;

    private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private void FocusSearch_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
        _viewModel.ShowResults();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                _viewModel.ClearSearch();
                e.Handled = true;
                break;

            // Enter opens the top result.
            case Key.Enter when _viewModel.Results.Count > 0:
                OpenRow(ResultsList.Items.Count > 0 ? ResultsList.Items[0] as ResultRow : null);
                e.Handled = true;
                break;

            // Down arrow moves from the search box into the results.
            case Key.Down when ResultsList.Items.Count > 0:
                _viewModel.ShowResults();
                ResultsList.SelectedIndex = 0;
                ResultsList.UpdateLayout();
                if (ResultsList.ItemContainerGenerator.ContainerFromIndex(0) is UIElement first) first.Focus();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Clicking the search box while a page is open shows the results again.</summary>
    private void SearchBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _viewModel.ShowResults();

    private void OpenableItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: ResultRow row })
        {
            OpenRow(row);
            e.Handled = true;
        }
    }

    private void OpenableItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is ListBoxItem { DataContext: ResultRow row })
        {
            OpenRow(row);
            e.Handled = true;
        }
    }

    private void OpenRow(ResultRow? row)
    {
        if (row is null) return;
        _viewModel.Open(row.Link);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>The mouse's back and forward side buttons.</summary>
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        switch (e.ChangedButton)
        {
            case MouseButton.XButton1:
                _viewModel.GoBack();
                e.Handled = true;
                break;
            case MouseButton.XButton2:
                _viewModel.GoForward();
                e.Handled = true;
                break;
        }
        if (e.Handled) CommandManager.InvalidateRequerySuggested();
    }

    // ---------------------------------------------------------------- the map

    /// <summary>How big pins are drawn: the inverse of the map's zoom, so they stay the same size on screen.</summary>
    public static readonly DependencyProperty PinScaleProperty =
        DependencyProperty.Register(nameof(PinScale), typeof(double), typeof(MainWindow),
            new PropertyMetadata(1.0, (d, e) => ((MainWindow)d).ScalePlaces()));

    public double PinScale
    {
        get => (double)GetValue(PinScaleProperty);
        set => SetValue(PinScaleProperty, value);
    }

    private const double MaxZoom = 8;

    /// <summary>How much the map picture is shrunk to fit the panel.</summary>
    private double Fit()
    {
        var map = _viewModel.Map;
        var w = MapView.ActualWidth;
        var h = MapView.ActualHeight;
        return w > 0 && h > 0 ? Math.Min(w / map.ImageWidth, h / map.ImageHeight) : 0;
    }

    private void ScalePlaces() => _viewModel?.Map.SetPinScale(PinScale, Fit());
    private Point? _dragFrom;
    private Point _panAtDrag;

    /// <summary>The map takes about half the page area, within sensible limits.</summary>
    private void SizeMapPanel()
    {
        var room = ActualWidth - 76;   // less the icon rail
        MapPanel.Width = Math.Clamp(room * 0.48, 420, 960);
        SizeMapFrame();
    }

    /// <summary>The map is as tall as the picture is for the panel's width (no empty bands), leaving room for the list.</summary>
    private void SizeMapFrame()
    {
        var map = _viewModel.Map;
        var width = MapPanel.Width - 36;
        var height = width * map.ImageHeight / Math.Max(1, map.ImageWidth);
        MapFrame.Height = Math.Min(height, Math.Max(240, ActualHeight * 0.55));
    }

    /// <summary>Zoom and move the map so the box (in-game coordinates) fills most of it.</summary>
    private void ZoomTo(Rect box)
    {
        var map = _viewModel.Map;
        var w = MapView.ActualWidth;
        var h = MapView.ActualHeight;
        if (w <= 0 || h <= 0) return;
        // Where the picture sits inside the view (it keeps its shape).
        var fit = Math.Min(w / map.ImageWidth, h / map.ImageHeight);
        var picW = map.ImageWidth * fit;
        var picH = map.ImageHeight * fit;
        var ox = (w - picW) / 2;
        var oy = (h - picH) / 2;
        var boxW = Math.Max(box.Width / 100 * picW, picW * 0.12);
        var boxH = Math.Max(box.Height / 100 * picH, picH * 0.12);
        var zoom = Math.Clamp(Math.Min(w / boxW, h / boxH) * 0.8, 1, MaxZoom);
        var cx = ox + (box.X + box.Width / 2) / 100 * picW;
        var cy = oy + (box.Y + box.Height / 2) / 100 * picH;
        MapZoom.ScaleX = MapZoom.ScaleY = zoom;
        MapPan.X = w / 2 - cx * zoom;
        MapPan.Y = h / 2 - cy * zoom;
        PinScale = 1 / zoom;
        ScalePlaces();
        KeepMapInView();
    }

    // ---------------------------------------------------------------- marks on the maps and the map's list

    /// <summary>
    /// A mark clicked: a hub on the page's map opens the big map on its quests (on the big map, zooms to them); one
    /// thing there opens it; several (quest givers standing together) offer a menu.
    /// </summary>
    private void Place_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: MapPlace place } element) return;
        var inPanel = IsInMapPanel(element);
        if (place.IsHub)
        {
            if (inPanel)
            {
                if (_viewModel.Map.Groups.FirstOrDefault(g => g.Title == place.Label) is { } group) _viewModel.Map.FocusCommand.Execute(group);
            }
            else
            {
                _viewModel.ShowPageMapCommand.Execute(place.Label);
            }
            return;
        }
        var openable = place.Openable;
        if (openable.Count == 1)
        {
            _viewModel.Open(openable[0].Link);
            return;
        }
        if (openable.Count == 0) return;
        var menu = new ContextMenu { PlacementTarget = element, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var entry in openable)
        {
            var item = new MenuItem { Header = entry.HasDetail ? $"{entry.Title}  ·  {entry.Detail}" : entry.Title };
            var link = entry.Link;
            item.Click += (_, _) => _viewModel.Open(link);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Place_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MapPlace place } element && IsInMapPanel(element)) _viewModel.Map.HighlightPlace(place);
    }

    private void Place_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement element && IsInMapPanel(element)) _viewModel.Map.HighlightPlace(null);
    }

    private void MapEntry_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MapEntry entry }) _viewModel.Map.Highlight(entry);
    }

    private void MapEntry_MouseLeave(object sender, MouseEventArgs e) => _viewModel.Map.Highlight(null);

    /// <summary>A click on the page's map (not on a mark) opens it large.</summary>
    private void HeroMap_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled) return;
        _viewModel.ShowPageMapCommand.Execute(null);
    }

    private bool IsInMapPanel(DependencyObject element)
    {
        for (var d = element; d is not null; d = VisualTreeHelper.GetParent(d))
            if (ReferenceEquals(d, MapPanel)) return true;
        return false;
    }

    private void ResetMapView()
    {
        MapZoom.ScaleX = MapZoom.ScaleY = 1;
        MapPan.X = MapPan.Y = 0;
        PinScale = 1;
    }

    private void MapFrame_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        var old = MapZoom.ScaleX;
        var zoom = Math.Clamp(old * (e.Delta > 0 ? 1.25 : 0.8), 1, MaxZoom);
        if (zoom == old) return;
        // Keep the point under the mouse where it is.
        var at = e.GetPosition(MapFrame);
        MapPan.X = at.X - (at.X - MapPan.X) * zoom / old;
        MapPan.Y = at.Y - (at.Y - MapPan.Y) * zoom / old;
        MapZoom.ScaleX = MapZoom.ScaleY = zoom;
        PinScale = 1 / zoom;
        KeepMapInView();
        e.Handled = true;
    }

    private void MapFrame_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ResetMapView();
            e.Handled = true;
            return;
        }
        _dragFrom = e.GetPosition(MapFrame);
        _panAtDrag = new Point(MapPan.X, MapPan.Y);
        MapFrame.CaptureMouse();
    }

    private void MapFrame_MouseMove(object sender, MouseEventArgs e)
    {
        // The game's coordinates under the mouse: percent of the zone map's width and height.
        var map = _viewModel.Map;
        if (map.HasImage && map.ImageWidth > 0 && map.ImageHeight > 0)
        {
            var at = e.GetPosition(MapSurface);
            var x = at.X / map.ImageWidth * 100;
            var y = at.Y / map.ImageHeight * 100;
            map.CursorText = x is >= 0 and <= 100 && y is >= 0 and <= 100
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{x:0.0}, {y:0.0}")
                : string.Empty;
        }

        if (_dragFrom is not { } from) return;
        var now = e.GetPosition(MapFrame);
        MapPan.X = _panAtDrag.X + now.X - from.X;
        MapPan.Y = _panAtDrag.Y + now.Y - from.Y;
        KeepMapInView();
    }

    private void MapFrame_MouseLeave(object sender, MouseEventArgs e) => _viewModel.Map.CursorText = string.Empty;

    private void MapFrame_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragFrom = null;
        MapFrame.ReleaseMouseCapture();
    }

    /// <summary>Don't let the map be dragged off the panel.</summary>
    private void KeepMapInView()
    {
        var zoom = MapZoom.ScaleX;
        var w = MapView.ActualWidth;
        var h = MapView.ActualHeight;
        MapPan.X = Math.Clamp(MapPan.X, w - w * zoom, 0);
        MapPan.Y = Math.Clamp(MapPan.Y, h - h * zoom, 0);
    }

    private void ScrollPageToTop() =>
        Dispatcher.InvokeAsync(() => PageScroll.ScrollToTop(), System.Windows.Threading.DispatcherPriority.Loaded);

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}
