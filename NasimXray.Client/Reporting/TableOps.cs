using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// Structural editing of FlowDocument tables. WPF's Table has no row/column insert or merge commands, so these work on a
// "grid map" (which cell owns which grid position, spans included) and keep every row consistent afterwards.
public static class TableOps
{
    public const double DefaultCellPadding = 4;

    // ---- locating -------------------------------------------------------------------------------------------------

    public static TableCell? FindCell(TextPointer? position)
    {
        DependencyObject? node = position?.Parent;
        while (node is not null and not TableCell)
            node = LogicalTreeHelper.GetParent(node);
        return node as TableCell;
    }

    public static Table? GetTable(TableCell cell) => (cell.Parent as TableRow)?.Parent is TableRowGroup group ? group.Parent as Table : null;

    public static List<TableRow> Rows(Table table) => table.RowGroups.SelectMany(g => g.Rows).ToList();

    // ---- grid map -------------------------------------------------------------------------------------------------

    public sealed class GridMap
    {
        public required List<TableRow> Rows { get; init; }
        public required int ColumnCount { get; init; }
        // Owner of each grid position (the cell that covers it), or null for a hole.
        public required TableCell?[,] Owner { get; init; }
        public required Dictionary<TableCell, (int Row, int Col)> Origin { get; init; }

        public int RowCount => Rows.Count;
    }

    public static GridMap Build(Table table)
    {
        var rows = Rows(table);
        var columns = Math.Max(table.Columns.Count, 1);

        // A pasted or damaged table can have more cells than declared columns: widen the declaration so nothing is lost.
        var widest = 0;
        foreach (var row in rows)
            widest = Math.Max(widest, row.Cells.Sum(c => Math.Max(c.ColumnSpan, 1)));
        while (table.Columns.Count < Math.Max(widest, 1))
            table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        columns = Math.Max(table.Columns.Count, 1);

        var owner = new TableCell?[rows.Count, columns];
        var origin = new Dictionary<TableCell, (int, int)>();

        for (var r = 0; r < rows.Count; r++)
        {
            var c = 0;
            foreach (var cell in rows[r].Cells)
            {
                while (c < columns && owner[r, c] is not null) c++;
                if (c >= columns) break;

                origin[cell] = (r, c);
                var rowSpan = Math.Max(cell.RowSpan, 1);
                var colSpan = Math.Max(cell.ColumnSpan, 1);
                for (var rr = r; rr < Math.Min(r + rowSpan, rows.Count); rr++)
                    for (var cc = c; cc < Math.Min(c + colSpan, columns); cc++)
                        owner[rr, cc] = cell;
                c += colSpan;
            }
        }

        return new GridMap { Rows = rows, ColumnCount = columns, Owner = owner, Origin = origin };
    }

    // ---- new tables and cells -------------------------------------------------------------------------------------

    public static Table CreateTable(int rows, int columns)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 8) };
        for (var c = 0; c < columns; c++)
            table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        for (var r = 0; r < rows; r++)
        {
            var row = new TableRow();
            for (var c = 0; c < columns; c++)
                row.Cells.Add(NewCell(null));
            group.Rows.Add(row);
        }
        ApplyBorders(table, BorderStyleKind.All);
        return table;
    }

    public static TableCell NewCell(TableCell? like)
    {
        var cell = new TableCell(new Paragraph { Margin = new Thickness(0) })
        {
            Padding = like?.Padding ?? new Thickness(DefaultCellPadding),
        };
        if (like is not null)
        {
            cell.BorderBrush = like.BorderBrush;
            cell.BorderThickness = like.BorderThickness;
        }
        return cell;
    }

    // ---- rows -----------------------------------------------------------------------------------------------------

    public static void InsertRow(Table table, TableCell reference, bool above)
    {
        var map = Build(table);
        var (row, _) = map.Origin[reference];
        var at = above ? row : row + Math.Max(reference.RowSpan, 1); // index the new row will take
        var group = (TableRowGroup)map.Rows[row].Parent;
        var newRow = new TableRow();

        var widened = new HashSet<TableCell>();
        for (var c = 0; c < map.ColumnCount; c++)
        {
            var owner = at < map.RowCount ? map.Owner[at, c] : null;
            var crossing = owner is not null && map.Origin[owner].Row < at;
            if (crossing)
            {
                // A cell that spans over the insertion line simply grows to include the new row.
                if (widened.Add(owner!)) owner!.RowSpan = Math.Max(owner.RowSpan, 1) + 1;
                c = map.Origin[owner!].Col + Math.Max(owner!.ColumnSpan, 1) - 1;
                continue;
            }

            var like = map.Owner[Math.Min(row, map.RowCount - 1), c] ?? reference;
            newRow.Cells.Add(NewCell(like));
        }

        var insertAfter = at > 0 ? map.Rows[at - 1] : null;
        if (insertAfter is not null && insertAfter.Parent is TableRowGroup g)
        {
            var index = g.Rows.IndexOf(insertAfter);
            g.Rows.Insert(index + 1, newRow);
        }
        else
        {
            group.Rows.Insert(0, newRow);
        }
    }

    public static bool DeleteRow(Table table, TableCell cell)
    {
        var map = Build(table);
        if (map.RowCount <= 1) return false;
        var (row, _) = map.Origin[cell];
        var tableRow = map.Rows[row];

        // Cells from earlier rows that reach into this row become one row shorter.
        var shortened = new HashSet<TableCell>();
        for (var c = 0; c < map.ColumnCount; c++)
            if (map.Owner[row, c] is { } o && map.Origin[o].Row < row && shortened.Add(o))
                o.RowSpan = Math.Max(o.RowSpan - 1, 1);

        // Cells that start here and reach further down move into the next row.
        var next = row + 1 < map.RowCount ? map.Rows[row + 1] : null;
        foreach (var starting in tableRow.Cells.ToList())
        {
            if (Math.Max(starting.RowSpan, 1) <= 1 || next is null) continue;
            var col = map.Origin[starting].Col;
            starting.RowSpan--;
            tableRow.Cells.Remove(starting);
            var index = next.Cells.Count(n => map.Origin.TryGetValue(n, out var o) && o.Col < col);
            next.Cells.Insert(Math.Min(index, next.Cells.Count), starting);
        }

        ((TableRowGroup)tableRow.Parent).Rows.Remove(tableRow);
        return true;
    }

    // ---- columns --------------------------------------------------------------------------------------------------

    public static void InsertColumn(Table table, TableCell reference, bool left)
    {
        var map = Build(table);
        var (_, col) = map.Origin[reference];
        var at = left ? col : col + Math.Max(reference.ColumnSpan, 1);

        var widened = new HashSet<TableCell>();
        for (var r = 0; r < map.RowCount; r++)
        {
            var owner = at < map.ColumnCount ? map.Owner[r, at] : null;
            var before = at > 0 ? map.Owner[r, at - 1] : null;

            // A cell that spans over the new column grows by one column instead of getting a neighbour.
            if (owner is not null && before is not null && ReferenceEquals(owner, before))
            {
                if (widened.Add(owner)) owner.ColumnSpan = Math.Max(owner.ColumnSpan, 1) + 1;
                continue;
            }

            // A row-spanning cell from above already covers this row's slot: nothing to add in this row.
            var coveredFromAbove = before is not null && map.Origin[before].Row < r && map.Origin[before].Col + Math.Max(before.ColumnSpan, 1) > at;
            if (coveredFromAbove) continue;

            var index = map.Rows[r].Cells.Count(c => map.Origin.TryGetValue(c, out var o) && o.Col < at);
            var like = map.Owner[r, Math.Min(Math.Max(at - 1, 0), map.ColumnCount - 1)] ?? reference;
            map.Rows[r].Cells.Insert(Math.Min(index, map.Rows[r].Cells.Count), NewCell(like));
        }

        table.Columns.Insert(Math.Min(at, table.Columns.Count), new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
    }

    public static bool DeleteColumn(Table table, TableCell cell)
    {
        var map = Build(table);
        if (map.ColumnCount <= 1) return false;
        var (_, col) = map.Origin[cell];

        var handled = new HashSet<TableCell>();
        for (var r = 0; r < map.RowCount; r++)
        {
            var owner = map.Owner[r, col];
            if (owner is null || !handled.Add(owner)) continue;

            if (Math.Max(owner.ColumnSpan, 1) > 1) owner.ColumnSpan--;
            else if (owner.Parent is TableRow tr) tr.Cells.Remove(owner);
        }

        table.Columns.RemoveAt(Math.Min(col, table.Columns.Count - 1));
        return true;
    }

    // ---- merge and split ------------------------------------------------------------------------------------------

    public static bool MergeRight(Table table, TableCell cell)
    {
        var map = Build(table);
        var (row, col) = map.Origin[cell];
        var nextCol = col + Math.Max(cell.ColumnSpan, 1);
        if (nextCol >= map.ColumnCount) return false;

        var neighbour = map.Owner[row, nextCol];
        if (neighbour is null || map.Origin[neighbour] != (row, nextCol) || Math.Max(neighbour.RowSpan, 1) != Math.Max(cell.RowSpan, 1))
            return false;

        cell.ColumnSpan = Math.Max(cell.ColumnSpan, 1) + Math.Max(neighbour.ColumnSpan, 1);
        MoveContent(neighbour, cell);
        ((TableRow)neighbour.Parent).Cells.Remove(neighbour);
        return true;
    }

    public static bool MergeDown(Table table, TableCell cell)
    {
        var map = Build(table);
        var (row, col) = map.Origin[cell];
        var nextRow = row + Math.Max(cell.RowSpan, 1);
        if (nextRow >= map.RowCount) return false;

        var neighbour = map.Owner[nextRow, col];
        if (neighbour is null || map.Origin[neighbour] != (nextRow, col) || Math.Max(neighbour.ColumnSpan, 1) != Math.Max(cell.ColumnSpan, 1))
            return false;

        cell.RowSpan = Math.Max(cell.RowSpan, 1) + Math.Max(neighbour.RowSpan, 1);
        MoveContent(neighbour, cell);
        ((TableRow)neighbour.Parent).Cells.Remove(neighbour);
        return true;
    }

    // Undoes one merge: a cell that spans columns gives up its last column, otherwise one that spans rows gives up its last row.
    public static bool Split(Table table, TableCell cell)
    {
        var map = Build(table);
        var (row, col) = map.Origin[cell];

        if (Math.Max(cell.ColumnSpan, 1) > 1)
        {
            cell.ColumnSpan--;
            var tr = (TableRow)cell.Parent;
            tr.Cells.Insert(tr.Cells.IndexOf(cell) + 1, NewCell(cell));
            // The new cell keeps the merged cell's height.
            tr.Cells[tr.Cells.IndexOf(cell) + 1].RowSpan = cell.RowSpan;
            return true;
        }

        if (Math.Max(cell.RowSpan, 1) > 1)
        {
            cell.RowSpan--;
            var freedRow = row + cell.RowSpan; // the bottom row of the old span
            var target = map.Rows[freedRow];
            var index = target.Cells.Count(c => map.Origin.TryGetValue(c, out var o) && o.Col < col);
            target.Cells.Insert(Math.Min(index, target.Cells.Count), NewCell(cell));
            return true;
        }

        return false;
    }

    private static void MoveContent(TableCell from, TableCell to)
    {
        foreach (var block in from.Blocks.ToList())
        {
            if (block is Paragraph p && !p.Inlines.Any()) continue; // an empty paragraph adds nothing but a blank line
            from.Blocks.Remove(block);
            to.Blocks.Add(block);
        }
        // Drop the placeholder empty paragraph of the surviving cell when real content arrived.
        if (to.Blocks.Count > 1 && to.Blocks.FirstBlock is Paragraph first && !first.Inlines.Any())
            to.Blocks.Remove(first);
    }

    // ---- widths and heights ---------------------------------------------------------------------------------------

    // Column widths are relative ("star") weights, so a table always fits the page and can never be cut off when printed.
    public static void EnsureStarColumns(Table table)
    {
        if (table.Columns.All(c => c.Width.IsStar)) return;
        foreach (var column in table.Columns) column.Width = new GridLength(1, GridUnitType.Star);
    }

    public static double ColumnShare(Table table, int column)
    {
        EnsureStarColumns(table);
        var total = table.Columns.Sum(c => c.Width.Value);
        return total <= 0 ? 0 : table.Columns[column].Width.Value / total * 100.0;
    }

    // Gives one column the stated share (percent) of the table width, scaling the other columns in proportion.
    public static void SetColumnShare(Table table, int column, double percent)
    {
        if (table.Columns.Count < 2) return;
        EnsureStarColumns(table);
        percent = Math.Clamp(percent, 5, 90);

        var others = table.Columns.Where((_, i) => i != column).Sum(c => c.Width.Value);
        if (others <= 0) return;
        var weight = percent / (100.0 - percent) * others;
        table.Columns[column].Width = new GridLength(weight, GridUnitType.Star);
    }

    public static void SetRowPadding(TableRow row, double padding)
    {
        foreach (var cell in row.Cells)
        {
            var p = cell.Padding;
            cell.Padding = new Thickness(p.Left, padding, p.Right, padding);
        }
    }

    // ---- borders and shading --------------------------------------------------------------------------------------

    public enum BorderStyleKind { All, Outside, Horizontal, HeaderLine, None }

    public static void ApplyBorders(Table table, BorderStyleKind style)
    {
        var map = Build(table);
        foreach (var (cell, (row, col)) in map.Origin)
        {
            var lastCol = col + Math.Max(cell.ColumnSpan, 1) >= map.ColumnCount;
            var lastRow = row + Math.Max(cell.RowSpan, 1) >= map.RowCount;
            double left = 0, top = 0, right = 0, bottom = 0;

            // Only left and top edges are drawn between cells (right and bottom only on the table's outer edge), so a
            // line between two cells is one line thick and not two.
            switch (style)
            {
                case BorderStyleKind.All:
                    left = 1; top = 1; right = lastCol ? 1 : 0; bottom = lastRow ? 1 : 0;
                    break;
                case BorderStyleKind.Outside:
                    left = col == 0 ? 1 : 0; top = row == 0 ? 1 : 0; right = lastCol ? 1 : 0; bottom = lastRow ? 1 : 0;
                    break;
                case BorderStyleKind.Horizontal:
                    top = 1; bottom = lastRow ? 1 : 0;
                    break;
                case BorderStyleKind.HeaderLine:
                    top = row == 0 ? 1 : 0; bottom = row + Math.Max(cell.RowSpan, 1) == 1 ? 1.5 : (lastRow ? 1 : 0);
                    break;
            }

            cell.BorderBrush = Brushes.Black;
            cell.BorderThickness = new Thickness(left, top, right, bottom);
        }
    }

    public static void Shade(IEnumerable<TableCell> cells, Color? color)
    {
        foreach (var cell in cells)
            // Transparent, not null: a null brush would be stored as a markup extension, which reports may not contain.
            cell.Background = color is { } c ? new SolidColorBrush(c) : Brushes.Transparent;
    }

    // ---- selection ------------------------------------------------------------------------------------------------

    public static List<TableCell> SelectedCells(Table table, TextSelection selection)
    {
        var cells = new List<TableCell>();
        foreach (var row in Rows(table))
            foreach (var cell in row.Cells)
                if (selection.Start.CompareTo(cell.ContentEnd) <= 0 && selection.End.CompareTo(cell.ContentStart) >= 0)
                    cells.Add(cell);

        if (cells.Count == 0 && FindCell(selection.Start) is { } single) cells.Add(single);
        return cells;
    }

    public static void Remove(Table table)
    {
        switch (table.Parent)
        {
            case FlowDocument doc: doc.Blocks.Remove(table); break;
            case Section section: section.Blocks.Remove(table); break;
            case TableCell cell: cell.Blocks.Remove(table); break;
            case ListItem item: item.Blocks.Remove(table); break;
        }
    }
}
