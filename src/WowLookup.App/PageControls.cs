using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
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
            SectionKind.Ladder => "LadderSection",
            SectionKind.SkillBars => "SkillBarsSection",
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
/// Hovering a row anywhere shows a card: an item's or a spell's in-game tooltip, or a short card for a quest, a
/// creature or an object. The card is read from the linked page the first time it's hovered; a row with nothing to
/// show gets no tooltip.
/// </summary>
public static class ItemTip
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached(
        "Row", typeof(IHoverSource), typeof(ItemTip), new PropertyMetadata(null, OnRowChanged));

    public static IHoverSource? GetRow(DependencyObject element) => (IHoverSource?)element.GetValue(RowProperty);

    public static void SetRow(DependencyObject element, IHoverSource? value) => element.SetValue(RowProperty, value);

    private static void OnRowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        element.ToolTipOpening -= Opening;
        if (e.NewValue is not IHoverSource { HasHover: true } row)
        {
            element.ClearValue(FrameworkElement.ToolTipProperty);
            return;
        }
        element.ToolTip = new ToolTip { Placement = PlacementMode.Mouse, HorizontalOffset = 14, VerticalOffset = 14 };
        // Items show at once, like the game; the other cards wait a little so moving down a list doesn't flash them.
        ToolTipService.SetInitialShowDelay(element, row.IsItem ? 250 : 550);
        ToolTipService.SetShowDuration(element, 60000);
        element.ToolTipOpening += Opening;
    }

    private static void Opening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement { ToolTip: ToolTip tip } element || GetRow(element)?.HoverContent is not { } content)
        {
            e.Handled = true;
            return;
        }
        // The window's tooltip look, found from the row (a tooltip isn't in the window until it opens).
        if (tip.Style is null && element.TryFindResource("GameTooltip") is Style style) tip.Style = style;
        var key = content is TooltipVm ? "TooltipCard" : "HoverCard";
        if (element.TryFindResource(key) is DataTemplate template) tip.ContentTemplate = template;
        tip.Content = content;
    }
}

/// <summary>
/// Numbers on a line, drawn to the width it's given. A class's spell: a dot for each rank at the level it's trained,
/// on the 1–60 line. A recipe: its skill-up colours (orange, yellow, green, grey) on the profession's skill line.
/// With <see cref="IsAxis"/> it draws the scale instead, for the top of the section.
/// </summary>
public sealed class MarkLine : FrameworkElement
{
    public static readonly DependencyProperty MarksProperty = DependencyProperty.Register(
        nameof(Marks), typeof(IReadOnlyList<int>), typeof(MarkLine), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnMarksChanged));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(SectionKind), typeof(MarkLine), new FrameworkPropertyMetadata(SectionKind.Ladder, FrameworkPropertyMetadataOptions.AffectsRender, OnMarksChanged));

    public static readonly DependencyProperty MaxProperty = DependencyProperty.Register(
        nameof(Max), typeof(int), typeof(MarkLine), new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsAxisProperty = DependencyProperty.Register(
        nameof(IsAxis), typeof(bool), typeof(MarkLine), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public IReadOnlyList<int>? Marks { get => (IReadOnlyList<int>?)GetValue(MarksProperty); set => SetValue(MarksProperty, value); }
    public SectionKind Kind { get => (SectionKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public int Max { get => (int)GetValue(MaxProperty); set => SetValue(MaxProperty, value); }
    public bool IsAxis { get => (bool)GetValue(IsAxisProperty); set => SetValue(IsAxisProperty, value); }

    // The game's skill-up colours, a little softened for the dark page.
    private static readonly Brush Orange = Frozen(0xFFFF8040), Yellow = Frozen(0xFFFFD84A), Green = Frozen(0xFF4ADE80), Grey = Frozen(0xFF6B7280);
    private static readonly Brush Dot = Frozen(0xFFF0B04A), Ink = Frozen(0xFF0A0B0E), Faint = Frozen(0xFF5C6270), Track = Frozen(0xFF2C313B);

    private static SolidColorBrush Frozen(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    private const double Pad = 6;

    private int Min => Kind == SectionKind.Ladder ? 1 : 0;
    private int Top => Kind == SectionKind.Ladder ? 60 : Math.Max(Max, 1);

    private double X(double value, double width) =>
        Pad + Math.Clamp((value - Min) / Math.Max(1.0, Top - Min), 0, 1) * Math.Max(0, width - 2 * Pad);

    protected override Size MeasureOverride(Size available) => new(Math.Min(80, double.IsInfinity(available.Width) ? 80 : available.Width), IsAxis ? 16 : 22);

    private static void OnMarksChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not MarkLine line || line.IsAxis) return;
        line.ToolTip = line.Marks is { Count: > 0 } marks ? line.Describe(marks) : null;
    }

    /// <summary>The same numbers in words, for hovering.</summary>
    private string Describe(IReadOnlyList<int> m)
    {
        if (Kind == SectionKind.Ladder)
            return m.Count == 1 ? $"Trained at level {m[0]}" : "Ranks at levels " + string.Join(", ", m);
        if (m.Count < 4) return string.Empty;
        var learn = m[0] > 0 ? $"Learned at {m[0]}. " : string.Empty;
        return $"{learn}Orange to {m[1]}, yellow to {m[2]}, green to {m[3]}, then grey (no more skill-ups).";
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 2 * Pad) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (IsAxis)
        {
            var ticks = Kind == SectionKind.Ladder ? new[] { 1, 10, 20, 30, 40, 50, 60 }
                : Enumerable.Range(0, Top / 75 + 1).Select(i => i * 75).ToArray();
            foreach (var t in ticks)
            {
                var text = new FormattedText(t.ToString(System.Globalization.CultureInfo.CurrentCulture), System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, Faint, dpi);
                var x = Math.Clamp(X(t, w) - text.Width / 2, 0, w - text.Width);
                dc.DrawText(text, new Point(x, (h - text.Height) / 2));
            }
            return;
        }

        var mid = h / 2;
        if (Kind == SectionKind.Ladder)
        {
            dc.DrawRectangle(Track, null, new Rect(Pad, mid - 1, w - 2 * Pad, 2));
            for (var level = 10; level < 60; level += 10)
                dc.DrawRectangle(Track, null, new Rect(X(level, w) - 0.5, mid - 4, 1, 8));
            if (Marks is not { Count: > 0 } ranks) return;
            if (ranks.Count > 1) dc.DrawRectangle(Dot, null, new Rect(X(ranks[0], w), mid - 1, X(ranks[^1], w) - X(ranks[0], w), 2));
            foreach (var level in ranks) dc.DrawEllipse(Dot, new Pen(Ink, 1.5), new Point(X(level, w), mid), 4.5, 4.5);
            return;
        }

        // A recipe: learn → yellow is orange, yellow → green is yellow, green → grey is green, then grey.
        dc.DrawRoundedRectangle(Track, null, new Rect(Pad, mid - 3, w - 2 * Pad, 6), 3, 3);
        if (Marks is not { Count: >= 4 } m) return;
        void Bar(Brush brush, int from, int to)
        {
            if (to <= from) return;
            dc.DrawRectangle(brush, null, new Rect(X(from, w), mid - 3, X(to, w) - X(from, w), 6));
        }
        if (m[0] > 0) Bar(Orange, m[0], m[1]);   // not drawn when the learning skill isn't known
        Bar(Yellow, m[1], m[2]);
        Bar(Green, m[2], m[3]);
        Bar(Grey, m[3], Math.Min(Top, m[3] + 25));
        if (m[0] > 0) dc.DrawRectangle(Dot, null, new Rect(X(m[0], w) - 1, mid - 6, 2, 12));
    }
}
