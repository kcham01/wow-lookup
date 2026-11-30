using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WowLookup.App.ViewModels;
using WowLookup.Core;
using WowLookup.Core.Pages;

namespace WowLookup.App;

/// <summary>
/// "WowLookup.exe --screenshots pages-folder out-folder": opens each page saved in the pages folder (one JSON file per
/// page, as the importer stores them) and saves a picture of the window, so the build can check how pages look.
/// </summary>
internal static class Screenshots
{
    public static async Task<int> RunAsync(string pagesFolder, string outFolder)
    {
        Directory.CreateDirectory(outFolder);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        var bindingLog = new TextWriterTraceListener(Path.Combine(outFolder, "binding-errors.txt"));
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingLog);

        try
        {
            var pages = Directory.GetFiles(pagesFolder, "*.json").OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => (Name: Path.GetFileNameWithoutExtension(f), Page: EntityPage.FromJson(File.ReadAllText(f))!))
                .ToList();
            var records = pages.Where(p => p.Page.Kind != EntityKind.Directory)
                .Select(p => new EntityRecord(p.Page.Kind, p.Page.Id, p.Page.Title, p.Page.Subtitle))
                .ToList();

            var dbPath = Path.Combine(Path.GetTempPath(), $"wowlookup-shots-{Guid.NewGuid():N}.db");
            LookupDatabase.OpenFile(dbPath).ReplaceAllEntities(records, pages.Select(p => p.Page));

            var window = new MainWindow(dbPath, checkForUpdates: false)
            {
                Width = 1440,
                Height = 900,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 0,
                Top = 0,
            };
            window.Show();
            var vm = window.ViewModel;
            await Settle();
            Save(window, Path.Combine(outFolder, "00-home.png"));

            vm.SearchText = "the";
            await Task.Delay(800);
            await Settle();
            Save(window, Path.Combine(outFolder, "01-search.png"));
            vm.SearchText = string.Empty;

            foreach (var (name, page) in pages)
            {
                vm.Open(new PageLink(page.Kind, page.Id));
                await WaitForMaps(vm);
                Save(window, Path.Combine(outFolder, name + ".png"));
                SaveWhole(window, Path.Combine(outFolder, name + "-full.png"));

                // A quest's first place, opened on the map beside the page.
                if (page.Kind == EntityKind.Quest && vm.CurrentPage?.AllRows().FirstOrDefault(r => r.HasSpot) is { } row)
                {
                    vm.ShowOnMapCommand.Execute(row);
                    await WaitFor(() => vm.Map.HasImage || vm.Map.Status.Length > 0 && !vm.Map.Status.StartsWith("Downloading", StringComparison.Ordinal), 20);
                    await Settle();
                    Save(window, Path.Combine(outFolder, name + "-map.png"));
                    vm.Map.Close();
                }
            }

            bindingLog.Flush();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outFolder, "error.txt"), ex.ToString());
            return 1;
        }
        finally
        {
            bindingLog.Flush();
        }
    }

    /// <summary>Wait until the page's maps have loaded (or 20 seconds), so the pictures show them.</summary>
    private static async Task WaitForMaps(MainViewModel vm)
    {
        await Settle();
        var page = vm.CurrentPage;
        if (page is null) return;
        var steps = page.MainSections.Where(s => s.Kind == SectionKind.Steps).SelectMany(s => s.Rows).Where(r => r.HasSpot).ToList();
        _ = steps.Select(r => r.MiniMap).ToList();   // start loading
        await WaitFor(() => (page.HeroMap?.HasImage ?? true) && steps.All(r => r.HasMiniMap), 20);

        // Icons of the rows on screen (the first sections, and the chosen boss's loot).
        var rows = page.MainSections.Concat(page.SideSections)
            .SelectMany(s => s.VisibleRows.Concat(s.SelectedTab?.Sections.SelectMany(t => t.VisibleRows) ?? Enumerable.Empty<RowVm>()))
            .Where(r => r.HasIcon).Take(60).ToList();
        _ = rows.Select(r => r.IconImage).ToList();
        await WaitFor(() => (!page.ShowIcon || page.HasIconImage) && rows.All(r => r.HasIconImage), 20);
        await Settle();
    }

    private static async Task WaitFor(Func<bool> done, int seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done() && DateTime.UtcNow < until) await Task.Delay(200);
    }

    private static async Task Settle()
    {
        await Task.Delay(300);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    /// <summary>The window as it looks.</summary>
    private static void Save(MainWindow window, string path)
    {
        if (window.Content is not FrameworkElement root) return;
        Write(Render(root, root.ActualWidth, root.ActualHeight), path);
    }

    /// <summary>The whole page, however long, below the header.</summary>
    private static void SaveWhole(MainWindow window, string path)
    {
        if (window.FindName("PageScroll") is not System.Windows.Controls.ScrollViewer scroll || scroll.Content is not FrameworkElement content) return;
        var width = scroll.ViewportWidth;
        var height = Math.Min(content.ActualHeight + content.Margin.Top + content.Margin.Bottom, 9000);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("WindowBrush"), null, new Rect(0, 0, width, height));
            var left = (width - content.ActualWidth) / 2;
            dc.DrawRectangle(Exact(content), null, new Rect(left, content.Margin.Top, content.ActualWidth, content.ActualHeight));
        }
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Write(bitmap, path);
    }

    private static RenderTargetBitmap Render(FrameworkElement element, double width, double height)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)element.FindResource("WindowBrush"), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(Exact(element), null, new Rect(0, 0, width, height));
        }
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    /// <summary>A brush that paints the element exactly where it is, ignoring anything drawn outside it (shadows).</summary>
    private static VisualBrush Exact(FrameworkElement element) => new(element)
    {
        Stretch = Stretch.None,
        AlignmentX = AlignmentX.Left,
        AlignmentY = AlignmentY.Top,
        ViewboxUnits = BrushMappingMode.Absolute,
        Viewbox = new Rect(0, 0, element.ActualWidth, element.ActualHeight),
    };

    private static void Write(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
