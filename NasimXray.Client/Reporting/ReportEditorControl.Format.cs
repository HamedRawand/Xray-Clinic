using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// Character and paragraph formatting, clipboard, undo/redo and the small menus of the Home tab.
public partial class ReportEditorControl
{
    private static readonly Color[] TextColors =
    {
        Colors.Black, Color.FromRgb(0x37, 0x41, 0x51), Color.FromRgb(0x6B, 0x72, 0x80), Color.FromRgb(0x9C, 0xA3, 0xAF),
        Color.FromRgb(0xB9, 0x1C, 0x1C), Color.FromRgb(0xEA, 0x58, 0x0C), Color.FromRgb(0xCA, 0x8A, 0x04), Color.FromRgb(0x15, 0x80, 0x3D),
        Color.FromRgb(0x0E, 0x74, 0x90), Color.FromRgb(0x1D, 0x4E, 0xD8), Color.FromRgb(0x6D, 0x28, 0xD9), Color.FromRgb(0xBE, 0x18, 0x5D),
    };

    private static readonly Color[] HighlightColors =
    {
        Color.FromRgb(0xFE, 0xF0, 0x8A), Color.FromRgb(0xBB, 0xF7, 0xD0), Color.FromRgb(0xA5, 0xF3, 0xFC), Color.FromRgb(0xFB, 0xCF, 0xE8),
        Color.FromRgb(0xFE, 0xD7, 0xAA), Color.FromRgb(0xDD, 0xD6, 0xFE), Color.FromRgb(0xE5, 0xE7, 0xEB), Color.FromRgb(0xFC, 0xA5, 0xA5),
    };

    private void Back() => EditorBox.Focus();

    // ---- clipboard / undo -----------------------------------------------------------------------------------------

    private void Undo_Click(object sender, RoutedEventArgs e) { if (EditorBox.CanUndo) EditorBox.Undo(); Back(); }
    private void Redo_Click(object sender, RoutedEventArgs e) { if (EditorBox.CanRedo) EditorBox.Redo(); Back(); }
    private void Cut_Click(object sender, RoutedEventArgs e) { EditorBox.Cut(); Back(); }
    private void Copy_Click(object sender, RoutedEventArgs e) { EditorBox.Copy(); Back(); }
    private void Paste_Click(object sender, RoutedEventArgs e) { EditorBox.Paste(); Back(); }
    private void Find_Click(object sender, RoutedEventArgs e) => OpenFind(replace: false);

    // ---- character formatting -------------------------------------------------------------------------------------

    private void Apply(DependencyProperty property, object value)
    {
        EditorBox.Selection.ApplyPropertyValue(property, value);
        Back();
    }

    private void Font_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || FontBox.SelectedItem is not string name) return;
        Apply(TextElement.FontFamilyProperty, new FontFamily(name));
    }

    private void FontBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var typed = FontBox.Text.Trim();
        var match = (FontBox.ItemsSource as IEnumerable<string>)?.FirstOrDefault(n => string.Equals(n, typed, StringComparison.CurrentCultureIgnoreCase));
        if (match is not null) Apply(TextElement.FontFamilyProperty, new FontFamily(match));
        e.Handled = true;
    }

    private void Size_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || SizeBox.SelectedItem is not string text) return;
        ApplySize(text);
    }

    private void SizeBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplySize(SizeBox.Text);
        e.Handled = true;
    }

    private void ApplySize(string text)
    {
        if (double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pt) && pt is >= 4 and <= 200)
            Apply(TextElement.FontSizeProperty, pt / 0.75);
    }

    private void Bold_Click(object sender, RoutedEventArgs e) =>
        Apply(TextElement.FontWeightProperty, BoldButton.IsChecked == true ? FontWeights.Bold : FontWeights.Normal);

    private void Italic_Click(object sender, RoutedEventArgs e) =>
        Apply(TextElement.FontStyleProperty, ItalicButton.IsChecked == true ? FontStyles.Italic : FontStyles.Normal);

    private void Underline_Click(object sender, RoutedEventArgs e) =>
        SetDecoration(TextDecorationLocation.Underline, UnderlineButton.IsChecked == true);

    private void Strike_Click(object sender, RoutedEventArgs e) =>
        SetDecoration(TextDecorationLocation.Strikethrough, StrikeButton.IsChecked == true);

    // Underline and strikethrough share one property, so each is switched on or off without losing the other.
    private void SetDecoration(TextDecorationLocation location, bool on)
    {
        var current = EditorBox.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        var next = new TextDecorationCollection();
        if (current is not null)
            foreach (var d in current)
                if (d.Location != location) next.Add(d);
        if (on) next.Add(new TextDecoration { Location = location });
        Apply(Inline.TextDecorationsProperty, next);
    }

    private void FontColor_Click(object sender, RoutedEventArgs e) =>
        ShowPalette(FontColorButton, TextColors, Res("Rte.Automatic"), color =>
        {
            var chosen = color ?? Colors.Black;
            FontColorBar.Background = new SolidColorBrush(chosen);
            Apply(TextElement.ForegroundProperty, new SolidColorBrush(chosen));
        });

    private void Highlight_Click(object sender, RoutedEventArgs e) =>
        ShowPalette(HighlightButton, HighlightColors, Res("Rte.NoHighlight"), color =>
        {
            HighlightBar.Background = new SolidColorBrush(color ?? Colors.White);
            // Transparent, not null: a null brush would be written to the stored report as a markup extension.
            Apply(TextElement.BackgroundProperty, color is { } c ? new SolidColorBrush(c) : Brushes.Transparent);
        });

    private void ShowPalette(Button anchor, Color[] colors, string noneLabel, Action<Color?> picked)
    {
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
        var panel = new WrapPanel { Width = 6 * 27 + 8 };
        foreach (var color in colors)
        {
            var swatch = new Button { Style = (Style)FindResource("SwatchButton"), Background = new SolidColorBrush(color), ToolTip = $"#{color.R:X2}{color.G:X2}{color.B:X2}" };
            swatch.Click += (_, _) => { popup.IsOpen = false; picked(color); };
            panel.Children.Add(swatch);
        }

        var none = new Button { Style = (Style)FindResource("RbButton"), Content = noneLabel, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(2, 6, 2, 0) };
        none.Click += (_, _) => { popup.IsOpen = false; picked(null); };

        popup.Child = new Border
        {
            Background = (Brush)FindResource("CardBackgroundBrush"),
            BorderBrush = (Brush)FindResource("InputBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6),
            Margin = new Thickness(0, 2, 0, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.2 },
            Child = new StackPanel { Children = { panel, none } },
        };
        popup.IsOpen = true;
    }

    // ---- lists and indentation ------------------------------------------------------------------------------------

    private void Bullets_Click(object sender, RoutedEventArgs e) { EditingCommands.ToggleBullets.Execute(null, EditorBox); Back(); }
    private void Numbers_Click(object sender, RoutedEventArgs e) { EditingCommands.ToggleNumbering.Execute(null, EditorBox); Back(); }
    private void Indent_Click(object sender, RoutedEventArgs e) { EditingCommands.IncreaseIndentation.Execute(null, EditorBox); Back(); }
    private void Outdent_Click(object sender, RoutedEventArgs e) { EditingCommands.DecreaseIndentation.Execute(null, EditorBox); Back(); }

    // ---- paragraph alignment and direction ------------------------------------------------------------------------

    // Left/right always mean the physical side of the page. In a right-to-left paragraph WPF counts from the other
    // edge, so the stored value is mirrored there (Dari reports are common).
    private void AlignLeft_Click(object sender, RoutedEventArgs e) => SetAlignment(HorizontalAlignment.Left);
    private void AlignCenter_Click(object sender, RoutedEventArgs e) => SetAlignment(HorizontalAlignment.Center);
    private void AlignRight_Click(object sender, RoutedEventArgs e) => SetAlignment(HorizontalAlignment.Right);
    private void AlignJustify_Click(object sender, RoutedEventArgs e) => SetAlignment(HorizontalAlignment.Stretch);

    private void SetAlignment(HorizontalAlignment physical)
    {
        foreach (var p in GetParagraphs(EditorBox.Selection))
        {
            var rtl = p.FlowDirection == FlowDirection.RightToLeft;
            p.TextAlignment = physical switch
            {
                HorizontalAlignment.Center => TextAlignment.Center,
                HorizontalAlignment.Stretch => TextAlignment.Justify,
                HorizontalAlignment.Left => rtl ? TextAlignment.Right : TextAlignment.Left,
                _ => rtl ? TextAlignment.Left : TextAlignment.Right,
            };
        }
        UpdateToolbar();
        Back();
    }

    private static HorizontalAlignment ToPhysical(Paragraph p)
    {
        var rtl = p.FlowDirection == FlowDirection.RightToLeft;
        return p.TextAlignment switch
        {
            TextAlignment.Center => HorizontalAlignment.Center,
            TextAlignment.Justify => HorizontalAlignment.Stretch,
            TextAlignment.Right => rtl ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            _ => rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
    }

    private void Ltr_Click(object sender, RoutedEventArgs e) => SetDirection(FlowDirection.LeftToRight);
    private void Rtl_Click(object sender, RoutedEventArgs e) => SetDirection(FlowDirection.RightToLeft);

    private void SetDirection(FlowDirection direction)
    {
        foreach (var p in GetParagraphs(EditorBox.Selection))
            p.FlowDirection = direction;
        UpdateToolbar();
        Back();
    }

    // ---- spacing --------------------------------------------------------------------------------------------------

    private void LineSpacing_Click(object sender, RoutedEventArgs e) =>
        ShowMenu(LineSpacingButton, new (string, Action)[]
        {
            ("1.0", () => ApplyLineSpacing(1.0)),
            ("1.15", () => ApplyLineSpacing(1.15)),
            ("1.5", () => ApplyLineSpacing(1.5)),
            ("2.0", () => ApplyLineSpacing(2.0)),
        });

    private void ApplyLineSpacing(double multiple)
    {
        foreach (var p in GetParagraphs(EditorBox.Selection))
        {
            if (multiple <= 1.0001)
            {
                p.ClearValue(Block.LineHeightProperty);
                p.ClearValue(Block.LineStackingStrategyProperty);
                continue;
            }

            var range = new TextRange(p.ContentStart, p.ContentEnd);
            var size = range.GetPropertyValue(TextElement.FontSizeProperty) is double s ? s : p.FontSize;
            p.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            p.LineHeight = size * 1.36 * multiple;
        }
        Back();
    }

    private void ParaSpacing_Click(object sender, RoutedEventArgs e) =>
        ShowMenu(ParaSpacingButton, new (string, Action)[]
        {
            (Res("Rte.SpaceAfter0"), () => ApplyParagraphSpacing(after: 0)),
            (Res("Rte.SpaceAfter6"), () => ApplyParagraphSpacing(after: 6)),
            (Res("Rte.SpaceAfter12"), () => ApplyParagraphSpacing(after: 12)),
            (Res("Rte.SpaceBefore0"), () => ApplyParagraphSpacing(before: 0)),
            (Res("Rte.SpaceBefore6"), () => ApplyParagraphSpacing(before: 6)),
            (Res("Rte.SpaceBefore12"), () => ApplyParagraphSpacing(before: 12)),
        });

    private void ApplyParagraphSpacing(double? before = null, double? after = null)
    {
        foreach (var p in GetParagraphs(EditorBox.Selection))
        {
            var m = p.Margin;
            p.Margin = new Thickness(m.Left, before is { } b ? b / 0.75 : m.Top, m.Right, after is { } a ? a / 0.75 : m.Bottom);
        }
        Back();
    }

    private void ShowMenu(FrameworkElement anchor, IEnumerable<(string Header, Action Action)> items)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        foreach (var (header, action) in items)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    // ---- insert ---------------------------------------------------------------------------------------------------

    // Forces the paragraph under the cursor to start on a new page when printed (the sheet itself does not show it).
    private void PageBreak_Click(object sender, RoutedEventArgs e)
    {
        foreach (var p in GetParagraphs(EditorBox.Selection))
            p.BreakPageBefore = !p.BreakPageBefore;
        var on = EditorBox.Selection.Start.Paragraph?.BreakPageBefore == true;
        PageInfoText.Text = Res(on ? "Rte.PageBreakOn" : "Rte.PageBreakOff");
        SchedulePageCount();
        Back();
    }

    private void HorizontalRule_Click(object sender, RoutedEventArgs e)
    {
        var rule = new Paragraph
        {
            Margin = new Thickness(0, 4, 0, 8),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(0, 0, 0, 1),
            FontSize = 2,
        };
        var current = EditorBox.Selection.End.Paragraph;
        var doc = EditorBox.Document;
        if (current?.Parent is FlowDocument)
            doc.Blocks.InsertAfter(current, rule);
        else
            doc.Blocks.Add(rule);
        // A normal paragraph follows the line, so typing continues in the usual font and not in the line's tiny one.
        var next = ReportDocumentIO.NewParagraph();
        doc.Blocks.InsertAfter(rule, next);
        EditorBox.CaretPosition = next.ContentStart;
        Back();
    }
}
