using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using WowLookup.App.ViewModels;
using WowLookup.Core.Pages;
using System.Windows.Controls.Primitives;

namespace WowLookup.App;

/// <summary>
/// Picks how a section is drawn from its kind: plain rows, steps, a chain, loot, tabs or chips. The templates are
/// window resources looked up by name, because a tab's template holds sections drawn by this selector again.
/// </summary>
public sealed class SectionTemplateSelector : DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        if (item is not SectionVm section || container is not FrameworkElement element) return base.SelectTemplate(item, container);
        var key = section.Kind switch
        {
            SectionKind.Chips => "ChipsSection",
            _ when section.Section.Side => "SideSection",
            SectionKind.Steps => "StepsSection",
            SectionKind.Progress => "ProgressSection",
            SectionKind.Loot => "LootSection",
            SectionKind.Tabs => "TabsSection",
            SectionKind.Switch => "SwitchSection",
            _ => "ListSection",
        };
        return element.TryFindResource(key) as DataTemplate;
    }
}

/// <summary>
/// Shows a page's summary sentence in a TextBlock: plain pieces as text, linked pieces as links that open their page.
/// </summary>
public static class SummaryText
{
    public static readonly DependencyProperty PiecesProperty = DependencyProperty.RegisterAttached(
        "Pieces", typeof(IReadOnlyList<PageText>), typeof(SummaryText), new PropertyMetadata(null, OnPiecesChanged));

    public static IReadOnlyList<PageText>? GetPieces(DependencyObject element) => (IReadOnlyList<PageText>?)element.GetValue(PiecesProperty);

    public static void SetPieces(DependencyObject element, IReadOnlyList<PageText>? value) => element.SetValue(PiecesProperty, value);

    private static void OnPiecesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text) return;
        text.Inlines.Clear();
        if (e.NewValue is not IReadOnlyList<PageText> pieces) return;
        foreach (var piece in pieces)
        {
            if (piece.Link is not { } link)
            {
                text.Inlines.Add(new Run(piece.Text));
                continue;
            }
            var hyperlink = new Hyperlink(new Run(piece.Text))
            {
                Foreground = ToneBrushes.Text,
                TextDecorations = null,
                Cursor = Cursors.Hand,
                FontWeight = FontWeights.SemiBold,
            };
            hyperlink.MouseEnter += (_, _) => hyperlink.TextDecorations = TextDecorations.Underline;
            hyperlink.MouseLeave += (_, _) => hyperlink.TextDecorations = null;
            hyperlink.Click += (_, _) =>
            {
                if (Window.GetWindow(text)?.DataContext is MainViewModel vm) vm.Open(link);
            };
            text.Inlines.Add(hyperlink);
        }
    }
}

/// <summary>A button on the icon rail: an icon, a word under it, and lit when its part of the app is open.</summary>
public sealed class RailButton : Button
{
    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(RailButton), new PropertyMetadata(false));

    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(RailButton), new PropertyMetadata(string.Empty));

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }
}

/// <summary>
/// Hovering an item anywhere shows its in-game tooltip. The tooltip is read from the item's page the first time it's
/// hovered; an item with nothing to show gets no tooltip.
/// </summary>
public static class ItemTip
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached(
        "Row", typeof(RowVm), typeof(ItemTip), new PropertyMetadata(null, OnRowChanged));

    public static RowVm? GetRow(DependencyObject element) => (RowVm?)element.GetValue(RowProperty);

    public static void SetRow(DependencyObject element, RowVm? value) => element.SetValue(RowProperty, value);

    private static void OnRowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        element.ToolTipOpening -= Opening;
        if (e.NewValue is not RowVm { IsItem: true })
        {
            element.ClearValue(FrameworkElement.ToolTipProperty);
            return;
        }
        element.ToolTip = new ToolTip { Placement = PlacementMode.Mouse, HorizontalOffset = 14, VerticalOffset = 14 };
        ToolTipService.SetInitialShowDelay(element, 250);
        ToolTipService.SetShowDuration(element, 60000);
        element.ToolTipOpening += Opening;
    }

    private static void Opening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement { ToolTip: ToolTip tip } element || GetRow(element)?.ItemTooltip is not { } content)
        {
            e.Handled = true;
            return;
        }
        // The window's tooltip look, found from the row (a tooltip isn't in the window until it opens).
        if (tip.Style is null && element.TryFindResource("GameTooltip") is Style style) tip.Style = style;
        if (tip.ContentTemplate is null && element.TryFindResource("TooltipCard") is DataTemplate template) tip.ContentTemplate = template;
        tip.Content = content;
    }
}
