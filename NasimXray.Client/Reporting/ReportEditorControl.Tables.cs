using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// The Table tab and the Insert > Table tool: the toolbar side of TableOps.
public partial class ReportEditorControl
{
    private static readonly int[] ColumnShares = { 10, 15, 20, 25, 30, 35, 40, 50, 60, 70, 80 };

    private static readonly Color[] ShadeColors =
    {
        Colors.White, Color.FromRgb(0xF3, 0xF4, 0xF6), Color.FromRgb(0xE5, 0xE7, 0xEB), Color.FromRgb(0xD1, 0xD5, 0xDB),
        Color.FromRgb(0xFE, 0xF3, 0xC7), Color.FromRgb(0xDC, 0xFC, 0xE7), Color.FromRgb(0xDB, 0xEA, 0xFE), Color.FromRgb(0xFC, 0xE7, 0xF3),
    };

    private void FillTableCombos()
    {
        _suppress = true;
        ColWidthBox.Items.Clear();
        foreach (var share in ColumnShares)
            ColWidthBox.Items.Add(new ComboBoxItem { Content = $"{share}%", Tag = (double)share });

        RowHeightBox.Items.Clear();
        foreach (var (key, pt) in new[] { ("Rte.RowCompact", 1.0), ("Rte.RowNormal", 3.0), ("Rte.RowRoomy", 6.0), ("Rte.RowTall", 12.0), ("Rte.RowExtraTall", 22.0) })
            RowHeightBox.Items.Add(new ComboBoxItem { Content = Res(key), Tag = pt });

        BorderBox.Items.Clear();
        foreach (var (key, kind) in new[]
                 {
                     ("Rte.BorderAll", TableOps.BorderStyleKind.All), ("Rte.BorderOutside", TableOps.BorderStyleKind.Outside),
                     ("Rte.BorderHorizontal", TableOps.BorderStyleKind.Horizontal), ("Rte.BorderHeader", TableOps.BorderStyleKind.HeaderLine),
                     ("Rte.BorderNone", TableOps.BorderStyleKind.None),
                 })
            BorderBox.Items.Add(new ComboBoxItem { Content = Res(key), Tag = kind });
        BorderBox.SelectedIndex = -1;
        BorderBox.Text = Res("Rte.Borders");
        _suppress = false;
    }

    // Shows the Table tab only while the cursor is inside a table, like Word's contextual tools.
    private void UpdateTableTab()
    {
        var cell = TableOps.FindCell(EditorBox.Selection.Start);
        var table = cell is null ? null : TableOps.GetTable(cell);
        TableTab.Visibility = table is null ? Visibility.Collapsed : Visibility.Visible;

        if (table is null)
        {
            if (ReferenceEquals(Ribbon.SelectedItem, TableTab)) Ribbon.SelectedItem = HomeTab;
            return;
        }

        var map = TableOps.Build(table);
        if (map.Origin.TryGetValue(cell!, out var origin) && origin.Col < table.Columns.Count)
            ColWidthBox.Text = $"{Math.Round(TableOps.ColumnShare(table, origin.Col))}%";
        RowHeightBox.Text = string.Empty;
    }

    private (Table Table, TableCell Cell)? CurrentTable()
    {
        var cell = TableOps.FindCell(EditorBox.Selection.Start);
        return cell is not null && TableOps.GetTable(cell) is { } table ? (table, cell) : null;
    }

    // Runs one structural edit as a single undo step and refreshes the toolbar and page count.
    private void Edit(Action action)
    {
        if (EditorBox.IsReadOnly) return;
        EditorBox.BeginChange();
        try { action(); }
        finally { EditorBox.EndChange(); }
        UpdateToolbar();
        SchedulePageCount();
        Back();
    }

    private void Cannot(string key) => PageInfoText.Text = Res(key);

    // ---- insert ---------------------------------------------------------------------------------------------------

    private void InsertTable_Click(object sender, RoutedEventArgs e)
    {
        var rows = NewTableRows.SelectedItem as int? ?? 3;
        var cols = NewTableCols.SelectedItem as int? ?? 3;

        Edit(() =>
        {
            var table = TableOps.CreateTable(rows, cols);
            var doc = EditorBox.Document;

            // Insert after the top-level block holding the cursor (after the whole table when the cursor is inside one).
            Block? anchor = EditorBox.Selection.End.Paragraph;
            if (TableOps.FindCell(EditorBox.Selection.End) is { } inCell && TableOps.GetTable(inCell) is { } outer) anchor = outer;
            while (anchor is not null && anchor.Parent is not FlowDocument)
                anchor = anchor.Parent as Block ?? (anchor.Parent as TextElement)?.Parent as Block;

            if (anchor is not null) doc.Blocks.InsertAfter(anchor, table);
            else doc.Blocks.Add(table);

            // Something to type under the table, and the cursor in its first cell.
            if (table.NextBlock is null) doc.Blocks.InsertAfter(table, ReportDocumentIO.NewParagraph());
            EditorBox.CaretPosition = ((Paragraph)table.RowGroups[0].Rows[0].Cells[0].Blocks.FirstBlock).ContentStart;
        });
    }

    // ---- rows and columns -----------------------------------------------------------------------------------------

    private void RowAbove_Click(object sender, RoutedEventArgs e) { if (CurrentTable() is { } t) Edit(() => TableOps.InsertRow(t.Table, t.Cell, above: true)); }
    private void RowBelow_Click(object sender, RoutedEventArgs e) { if (CurrentTable() is { } t) Edit(() => TableOps.InsertRow(t.Table, t.Cell, above: false)); }
    private void ColLeft_Click(object sender, RoutedEventArgs e) { if (CurrentTable() is { } t) Edit(() => TableOps.InsertColumn(t.Table, t.Cell, left: true)); }
    private void ColRight_Click(object sender, RoutedEventArgs e) { if (CurrentTable() is { } t) Edit(() => TableOps.InsertColumn(t.Table, t.Cell, left: false)); }

    private void DeleteRow_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        var map = TableOps.Build(t.Table);
        if (map.RowCount <= 1) { DeleteTable_Click(sender, e); return; }
        Edit(() =>
        {
            var row = map.Origin[t.Cell].Row;
            var target = row < map.RowCount - 1 ? map.Rows[row + 1] : map.Rows[row - 1];
            TableOps.DeleteRow(t.Table, t.Cell);
            if (target.Cells.FirstOrDefault()?.Blocks.FirstBlock is Paragraph p) EditorBox.CaretPosition = p.ContentStart;
        });
    }

    private void DeleteCol_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        if (TableOps.Build(t.Table).ColumnCount <= 1) { DeleteTable_Click(sender, e); return; }
        Edit(() =>
        {
            var table = t.Table;
            var rows = TableOps.Rows(table);
            TableOps.DeleteColumn(table, t.Cell);
            if (rows.FirstOrDefault()?.Cells.FirstOrDefault()?.Blocks.FirstBlock is Paragraph p) EditorBox.CaretPosition = p.ContentStart;
        });
    }

    private void DeleteTable_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        if (MessageBox.Show(Window.GetWindow(this), Res("Rte.ConfirmDeleteTable"), Res("App.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        Edit(() =>
        {
            var doc = EditorBox.Document;
            var after = t.Table.NextBlock ?? t.Table.PreviousBlock;
            TableOps.Remove(t.Table);
            if (doc.Blocks.Count == 0) doc.Blocks.Add(ReportDocumentIO.NewParagraph());
            if (after is Paragraph p) EditorBox.CaretPosition = p.ContentStart;
        });
    }

    // ---- merge / split --------------------------------------------------------------------------------------------

    private void MergeRight_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        var ok = false;
        Edit(() => ok = TableOps.MergeRight(t.Table, t.Cell));
        if (!ok) Cannot("Rte.CannotMerge");
    }

    private void MergeDown_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        var ok = false;
        Edit(() => ok = TableOps.MergeDown(t.Table, t.Cell));
        if (!ok) Cannot("Rte.CannotMerge");
    }

    private void SplitCell_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        var ok = false;
        Edit(() => ok = TableOps.Split(t.Table, t.Cell));
        if (!ok) Cannot("Rte.CannotSplit");
    }

    // ---- size, borders, shading -----------------------------------------------------------------------------------

    private void ColWidth_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || ColWidthBox.SelectedItem is not ComboBoxItem { Tag: double share } || CurrentTable() is not { } t) return;
        var map = TableOps.Build(t.Table);
        if (!map.Origin.TryGetValue(t.Cell, out var origin) || origin.Col >= t.Table.Columns.Count) return;
        Edit(() => TableOps.SetColumnShare(t.Table, origin.Col, share));
    }

    private void RowHeight_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || RowHeightBox.SelectedItem is not ComboBoxItem { Tag: double pt } || CurrentTable() is not { } t) return;
        Edit(() =>
        {
            var rows = TableOps.SelectedCells(t.Table, EditorBox.Selection)
                .Select(c => c.Parent).OfType<TableRow>().Distinct().ToList();
            foreach (var row in rows) TableOps.SetRowPadding(row, pt / 0.75);
        });
    }

    private void Borders_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || BorderBox.SelectedItem is not ComboBoxItem { Tag: TableOps.BorderStyleKind kind } || CurrentTable() is not { } t) return;
        Edit(() => TableOps.ApplyBorders(t.Table, kind));
        _suppress = true;
        BorderBox.SelectedIndex = -1;
        BorderBox.Text = Res("Rte.Borders");
        _suppress = false;
    }

    private void Shade_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTable() is not { } t) return;
        ShowPalette(ShadeButton, ShadeColors, Res("Rte.NoShading"), color =>
            Edit(() => TableOps.Shade(TableOps.SelectedCells(t.Table, EditorBox.Selection), color)));
    }

    // ---- keyboard -------------------------------------------------------------------------------------------------

    // Tab moves to the next cell, Shift+Tab to the previous one; Tab in the last cell adds a row, as in Word.
    private void MoveToNextCell(TableCell cell, bool backwards)
    {
        var table = TableOps.GetTable(cell);
        if (table is null) return;

        var cells = TableOps.Rows(table).SelectMany(r => r.Cells).ToList();
        var index = cells.IndexOf(cell);
        TableCell? target = null;

        if (backwards) target = index > 0 ? cells[index - 1] : null;
        else if (index + 1 < cells.Count) target = cells[index + 1];
        else if (!EditorBox.IsReadOnly)
        {
            var lastRow = TableOps.Rows(table).Last();
            Edit(() => TableOps.InsertRow(table, lastRow.Cells[0], above: false));
            target = TableOps.Rows(table).Last().Cells.FirstOrDefault();
        }

        if (target?.Blocks.FirstBlock is { } block)
            EditorBox.CaretPosition = block.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
    }
}
