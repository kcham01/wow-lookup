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
    {
        InitializeComponent();

        var path = MainViewModel.DefaultDatabasePath();
        var database = LookupDatabase.OpenFile(path);
        _viewModel = new MainViewModel(database, path);
        DataContext = _viewModel;
        _viewModel.PageOpened += (_, _) => ScrollPageToTop();

        Loaded += async (_, _) =>
        {
            SearchBox.Focus();
            await _viewModel.Import.CheckForUpdatesAsync();
        };
    }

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

    /// <summary>Clicking a sidebar item shows that section, even when it's already selected.</summary>
    private void SidebarList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(SidebarList, (DependencyObject)e.OriginalSource) is ListBoxItem)
            Dispatcher.InvokeAsync(_viewModel.ShowSection);
    }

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

    private void ScrollPageToTop()
    {
        // The page list is created by its template; find its scroll viewer once it exists.
        Dispatcher.InvokeAsync(() =>
        {
            if (FindChild<ScrollViewer>(PageLines) is { } scroll) scroll.ScrollToTop();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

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
