using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using WowLookup.App.ViewModels;
using WowLookup.Core.Pages;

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
