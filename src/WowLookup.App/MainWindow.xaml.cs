using System.Windows;
using System.Windows.Input;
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
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                _viewModel.ClearSearch();
                e.Handled = true;
                break;

            // Down arrow moves from the search box into the results.
            case Key.Down when ResultsList.Items.Count > 0:
                ResultsList.SelectedIndex = 0;
                if (ResultsList.ItemContainerGenerator.ContainerFromIndex(0) is UIElement first) first.Focus();
                e.Handled = true;
                break;
        }
    }
}
