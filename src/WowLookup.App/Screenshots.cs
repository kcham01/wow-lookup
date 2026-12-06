using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Documents;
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
                .Select(p => new EntityRecord(p.Page.Kind, p.Page.Id, p.Page.Title, p.Page.Subtitle) { Icon = p.Page.Icon, Tone = (int)p.Page.TitleTone })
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
            // Results with icons and portraits: creatures and their drops.
            vm.SearchText = "dark";
            await Task.Delay(800);
            await Settle();
            await WaitFor(() => vm.Results.Where(r => r.HasIcon).Take(12).All(r => r.IconImage is not null), 20);
            Save(window, Path.Combine(outFolder, "01-search-icons.png"));
            // What hovering a search result shows: the first item's tooltip and the first creature's card.
            foreach (var (kind, file) in new[] { (EntityKind.Item, "01-search-hover-item.png"), (EntityKind.Npc, "01-search-hover-npc.png") })
                if (vm.Results.FirstOrDefault(r => r.Kind == kind && r.HoverContent is not null) is { HoverContent: { } hover })
                {
                    if (hover is HoverCardVm { HasIcon: true } card) await WaitFor(() => card.HasIconImage, 8);
                    SaveTooltip(window, hover, Path.Combine(outFolder, file));
                }
            vm.SearchText = string.Empty;

            foreach (var (name, page) in pages)
            {
                vm.Open(new PageLink(page.Kind, page.Id));
                await WaitForMaps(vm);
                Save(window, Path.Combine(outFolder, name + ".png"));
                SaveWhole(window, Path.Combine(outFolder, name + "-full.png"));
                // What the page shows, as text: each section and its rows, to check against the page's data.
                if (vm.CurrentPage is { } shown)
                {
                    var lines = new List<string> { $"== {name}: {shown.Page.Title}" };
                    foreach (var section in shown.MainSections.Concat(shown.SideSections))
                    {
                        lines.Add($"[{section.Kind}] {section.Section.Title}: {section.Rows.Count} rows, {section.VisibleRows.Count} visible");
                        lines.AddRange(section.VisibleRows.Select(r => $"    {r.Text} | {r.Sub} | {r.Detail} | {r.Tag}"));
                    }
                    File.AppendAllLines(Path.Combine(outFolder, "pages.txt"), lines);
                }

                // A quest's step on the big map beside the page: the one with creatures' spawns if there is one,
                // then the same with one creature's line hovered.
                if (page.Kind == EntityKind.Quest && vm.CurrentPage is { } quest
                    && (quest.AllRows().FirstOrDefault(r => r.Row.Spawns is { Count: > 1 }) ?? quest.AllRows().FirstOrDefault(r => r.HasSpot)) is { } row)
                {
                    vm.ShowOnMapCommand.Execute(row);
                    await WaitForMap(vm);
                    Save(window, Path.Combine(outFolder, name + "-map.png"));
                    if (vm.Map.Groups.SelectMany(g => g.Entries).FirstOrDefault(e => e.IsChild) is { } child)
                    {
                        vm.Map.Highlight(child);
                        await Settle();
                        Save(window, Path.Combine(outFolder, name + "-map-hover.png"));
                    }
                    vm.Map.Close();
                }

                // A zone's or creature's map, large.
                if (page.Kind is EntityKind.Zone or EntityKind.Npc && vm.CurrentPage?.HasHeroMap == true)
                {
                    vm.ShowPageMapCommand.Execute(null);
                    await WaitForMap(vm);
                    Save(window, Path.Combine(outFolder, name + "-map.png"));
                    // The first group switched off (a layer), and where the coordinates under the mouse are shown.
                    if (vm.Map.HasLayers)
                    {
                        vm.Map.ToggleGroup(vm.Map.Groups[0]);
                        vm.Map.CursorText = "50.0, 50.0";
                        await Settle();
                        Save(window, Path.Combine(outFolder, name + "-map-layers.png"));
                    }
                    vm.Map.Close();
                }

                // A zone as the other faction sees it.
                if (page.Kind == EntityKind.Zone)
                {
                    vm.Faction = "A";
                    await WaitForMaps(vm);
                    Save(window, Path.Combine(outFolder, name + "-alliance.png"));
                    vm.Faction = "H";
                    await WaitForMaps(vm);
                }

                // Recipes sorted by type.
                if (vm.CurrentPage?.MainSections.FirstOrDefault(s => s.Kind == SectionKind.Switch) is { Tabs.Count: > 1 } recipes)
                {
                    recipes.SelectedTab = recipes.Tabs[1];
                    await WaitForMaps(vm);
                    SaveWhole(window, Path.Combine(outFolder, name + "-type-full.png"));
                    recipes.SelectedTab = recipes.Tabs[0];
                }

                // The tooltip an item row shows when hovered (drawn on its own: a tooltip is a window of its own).
                if (vm.CurrentPage?.AllRows().FirstOrDefault(r => r.IsItem && r.ItemTooltip is not null) is { } itemRow)
                {
                    try
                    {
                        SaveTooltip(window, itemRow.ItemTooltip!, Path.Combine(outFolder, name + "-tooltip.png"));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ResourceReferenceKeyNotFoundException or System.Windows.Markup.XamlParseException)
                    {
                        File.AppendAllText(Path.Combine(outFolder, "tooltip-errors.txt"), name + ": " + ex + Environment.NewLine);
                    }
                }

                // The card a quest, creature or spell row shows when hovered (its picture given time to load).
                if (vm.CurrentPage?.AllRows().FirstOrDefault(r => r.Link?.Kind is EntityKind.Quest or EntityKind.Npc or EntityKind.Spell && r.HoverContent is not null) is { } hoverRow)
                {
                    if (hoverRow.HoverContent is HoverCardVm { HasIcon: true } hover) await WaitFor(() => hover.HasIconImage, 8);
                    try
                    {
                        SaveTooltip(window, hoverRow.HoverContent!, Path.Combine(outFolder, name + "-hover.png"));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ResourceReferenceKeyNotFoundException or System.Windows.Markup.XamlParseException)
                    {
                        File.AppendAllText(Path.Combine(outFolder, "tooltip-errors.txt"), name + ": " + ex + Environment.NewLine);
                    }
                }
            }

            // The class switch: a zone as a rogue sees it (other classes' quests left out), with the picker open.
            if (pages.FirstOrDefault(p => p.Page.Kind == EntityKind.Zone) is { Page: { } zone })
            {
                vm.SelectedClass = vm.ClassChoices.First(c => c.Name == "Rogue");
                vm.Open(new PageLink(zone.Kind, zone.Id));
                await WaitForMaps(vm);
                vm.IsClassPickerOpen = true;
                await Settle();
                Save(window, Path.Combine(outFolder, "99-class-rogue.png"));
                vm.IsClassPickerOpen = false;
                vm.SelectedClass = vm.ClassChoices[0];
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

    private static async Task WaitForMap(MainViewModel vm)
    {
        await WaitFor(() => vm.Map.HasImage || vm.Map.Status.Length > 0 && !vm.Map.Status.StartsWith("Downloading", StringComparison.Ordinal), 20);
        await Settle();
        await Task.Delay(300);
        await Settle();
    }

    /// <summary>An item's tooltip as it shows on hover.</summary>
    private static void SaveTooltip(MainWindow window, object tooltip, string path)
    {
        var card = new System.Windows.Controls.ContentControl
        {
            Content = tooltip,
            ContentTemplate = (DataTemplate)window.FindResource(tooltip is TooltipVm ? "TooltipCard" : "HoverCard"),
        };
        var frame = new System.Windows.Controls.Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF7, 0x0C, 0x10, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x46, 0x50, 0x6B)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(13, 10, 13, 11),
            Child = card,
        };
        frame.SetValue(TextElement.FontFamilyProperty, window.FontFamily);
        frame.Measure(new Size(400, double.PositiveInfinity));
        frame.Arrange(new Rect(frame.DesiredSize));
        frame.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth), (int)Math.Ceiling(frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(frame);
        Write(bitmap, path);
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
        // Pictures that arrived since the last layout pass change heights: lay out again before measuring.
        window.UpdateLayout();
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
