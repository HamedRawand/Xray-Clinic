using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Xps.Packaging;
using Microsoft.Win32;
using Serilog;

namespace NasimXray.Client.Reporting;

// Print preview: the report as real A4 pages (a temporary XPS of exactly what the printer would receive), with Print and
// PDF export. Black and white is on by default, which is what most clinic printers print anyway.
// On pre-printed letterhead paper the clinic's letterhead picture can be shown behind the text in the preview and the PDF;
// it is never sent to the printer, because the paper already has it.
public partial class ReportPreviewWindow : Window
{
    private readonly Func<ReportLayout, bool, ImageSource?, ReportPaginator> _factory;
    private readonly ReportLayout _reportLayout;
    private readonly string _fileBaseName;
    private ReportPaperSettings _paper = ReportPaperSettings.Load();
    private XpsDocument? _xps;
    private string? _xpsPath;
    private bool _starting = true;

    // factory(effective layout, blackAndWhite, letterhead picture or null) builds a fresh paginator over a fresh copy of the report.
    public ReportPreviewWindow(Func<ReportLayout, bool, ImageSource?, ReportPaginator> paginatorFactory, ReportLayout reportLayout, string fileBaseName)
    {
        InitializeComponent();
        _factory = paginatorFactory;
        _reportLayout = reportLayout;
        _fileBaseName = fileBaseName;

        PrintOnBox.Items.Add(new ComboBoxItem { Content = Res("Rte.PrintOnSystem"), Tag = false });
        PrintOnBox.Items.Add(new ComboBoxItem { Content = Res("Rte.PrintOnPrePrinted"), Tag = true });
        PrintOnBox.SelectedIndex = _paper.PrePrinted ? 1 : 0;
        SyncLetterheadCheck();

        Loaded += (_, _) => { _starting = false; Render(); };
        Closed += (_, _) => Cleanup();
    }

    private string Res(string key) => (string)FindResource(key);

    private bool BlackWhite => BlackWhiteCheck.IsChecked == true;

    // The letterhead picture is offered only on pre-printed paper and only when one has been chosen in the paper setup.
    private void SyncLetterheadCheck()
    {
        var available = _paper.PrePrinted && _paper.LoadLetterhead() is not null;
        LetterheadCheck.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
    }

    private ReportLayout Layout => _reportLayout.WithPaper(_paper);

    private ImageSource? Letterhead => _paper.PrePrinted && LetterheadCheck.Visibility == Visibility.Visible && LetterheadCheck.IsChecked == true
        ? _paper.LoadLetterhead() : null;

    private void Render()
    {
        try
        {
            Cleanup();
            var paginator = _factory(Layout, BlackWhite, Letterhead);
            _xpsPath = Path.Combine(Path.GetTempPath(), $"dcm_report_{Guid.NewGuid():N}.xps");
            using (var writing = new XpsDocument(_xpsPath, FileAccess.ReadWrite))
                XpsDocument.CreateXpsDocumentWriter(writing).Write(paginator);

            _xps = new XpsDocument(_xpsPath, FileAccess.Read);
            Viewer.Document = _xps.GetFixedDocumentSequence();
            StatusText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, Res("Rte.PreviewPages"), paginator.PageCount);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not build the report preview");
            MessageBox.Show(this, ex.Message, Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Cleanup()
    {
        Viewer.Document = null;
        try { _xps?.Close(); } catch { /* already closed */ }
        _xps = null;
        if (_xpsPath is not null)
        {
            try { File.Delete(_xpsPath); } catch { /* temp file still in use: the OS cleans the temp folder */ }
            _xpsPath = null;
        }
    }

    private void PrintOn_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_starting || PrintOnBox.SelectedItem is not ComboBoxItem { Tag: bool prePrinted }) return;
        _paper.PrePrinted = prePrinted;
        try { _paper.Save(); } catch (Exception ex) { Log.Warning(ex, "Could not save the report paper mode"); }
        SyncLetterheadCheck();
        Render();
    }

    private void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (!_starting && IsLoaded) Render();
    }

    private void BlackWhite_Changed(object sender, RoutedEventArgs e)
    {
        if (!_starting && IsLoaded) Render();
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Never with the letterhead picture: on pre-printed paper the paper has it; on our own page we draw our own.
            var layout = Layout;
            ReportPrinting.Print(this, _factory(layout, BlackWhite, null), layout, BlackWhite, _fileBaseName);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Report printing failed");
            MessageBox.Show(this, ex.Message, Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = Res("Rte.ExportPdf"),
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = _fileBaseName + ".pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
            var layout = Layout;
            ReportPrinting.ExportPdf(_factory(layout, BlackWhite, Letterhead), layout, dialog.FileName, BlackWhite);
            StatusText.Text = Res("Rte.PdfSaved");
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "PDF export failed");
            MessageBox.Show(this, ex.Message, Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            System.Windows.Input.Mouse.OverrideCursor = null;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
