using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NasimXray.Shared.Reports;
using Serilog;

namespace NasimXray.Client.Reporting;

// A picture ready to go into a report: a PNG or JPEG that has been shrunk to a sensible size.
public sealed record PreparedPicture(byte[] Bytes, bool IsPng, int PixelWidth, int PixelHeight)
{
    public string DataUri => (IsPng ? "data:image/png;base64," : "data:image/jpeg;base64,") + Convert.ToBase64String(Bytes);
}

// Pictures in a report are stored inside the report text: every <Image> carries its own bytes in Tag as a data: URI
// (ReportDocumentGuard.IsPictureData decides what is acceptable) and has no Source in the stored text. WPF cannot save
// a picture's pixels into XAML by itself, so this class turns files / clipboard images into small PNG or JPEG data,
// and puts the Source back on every Image when a stored report is opened.
public static class ReportPictures
{
    public const int MaxPixelWidth = 1600;   // about 220 dpi across an A4 text column: plenty for a report
    public const int MaxPixelHeight = 2400;
    public const int MaxBytes = 900 * 1024;  // per picture after shrinking; the whole report may hold 30 of them

    public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

    public static bool IsPictureFile(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // ---- preparing -----------------------------------------------------------------------------------------------

    // Returns null and a resource key (Rte.PictureUnreadable / Rte.PictureTooLarge) when the file cannot be used.
    public static PreparedPicture? FromFile(string path, out string? errorKey)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) { errorKey = "Rte.PictureUnreadable"; return null; }
            if (info.Length > 60L * 1024 * 1024) { errorKey = "Rte.PictureTooLarge"; return null; }
            return FromBytes(File.ReadAllBytes(path), out errorKey);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read a picture file");
            errorKey = "Rte.PictureUnreadable";
            return null;
        }
    }

    public static PreparedPicture? FromBytes(byte[] data, out string? errorKey)
    {
        try
        {
            using var stream = new MemoryStream(data);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) { errorKey = "Rte.PictureUnreadable"; return null; }
            var frame = decoder.Frames[0];
            frame.Freeze();
            return FromBitmap(frame, preferPng: decoder is not JpegBitmapDecoder, ReadOrientation(frame), out errorKey);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Warning(ex, "Could not decode a picture");
            errorKey = "Rte.PictureUnreadable";
            return null;
        }
    }

    // A clipboard bitmap has no file behind it: flat graphics (screenshots) go through PNG first, photos through JPEG.
    public static PreparedPicture? FromBitmap(BitmapSource source, bool preferPng, int orientation, out string? errorKey)
    {
        errorKey = null;
        try
        {
            if (source.PixelWidth < 1 || source.PixelHeight < 1) { errorKey = "Rte.PictureUnreadable"; return null; }

            var scale = Math.Min(1.0, Math.Min(MaxPixelWidth / (double)source.PixelWidth, MaxPixelHeight / (double)source.PixelHeight));
            var quality = 88;

            for (var attempt = 0; attempt < 7; attempt++)
            {
                var flat = Flatten(source, scale);
                BitmapSource final = Rotate(flat, orientation);
                final.Freeze();

                // Screenshots and drawings are usually much smaller (and sharper) as PNG; photographs are not.
                if (preferPng && (long)final.PixelWidth * final.PixelHeight <= 2_500_000)
                {
                    var png = Encode(new PngBitmapEncoder(), final);
                    if (png.Length <= MaxBytes) return new PreparedPicture(png, true, final.PixelWidth, final.PixelHeight);
                }

                var jpeg = Encode(new JpegBitmapEncoder { QualityLevel = quality }, final);
                if (jpeg.Length <= MaxBytes) return new PreparedPicture(jpeg, false, final.PixelWidth, final.PixelHeight);

                scale *= 0.8;
                quality = Math.Max(60, quality - 6);
            }

            errorKey = "Rte.PictureTooLarge";
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Warning(ex, "Could not prepare a picture");
            errorKey = "Rte.PictureUnreadable";
            return null;
        }
    }

    // Draws the picture on white at the wanted scale: removes transparency (JPEG has none) and shrinks with good quality.
    private static BitmapSource Flatten(BitmapSource source, double scale)
    {
        var width = Math.Max(1, (int)Math.Round(source.PixelWidth * scale));
        var height = Math.Max(1, (int)Math.Round(source.PixelHeight * scale));
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            dc.DrawImage(source, new Rect(0, 0, width, height));
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    // EXIF orientation of phone / camera photos: 3 = upside down, 6 = turned right, 8 = turned left.
    private static BitmapSource Rotate(BitmapSource source, int orientation)
    {
        var angle = orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        return angle == 0 ? source : new TransformedBitmap(source, new RotateTransform(angle));
    }

    private static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata && metadata.GetQuery("/app1/ifd/{ushort=274}") is ushort value)
                return value;
        }
        catch (Exception)
        {
            // No (readable) metadata: the picture is used as it is.
        }
        return 1;
    }

    private static byte[] Encode(BitmapEncoder encoder, BitmapSource image)
    {
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // ---- in the document ------------------------------------------------------------------------------------------

    // The width a new picture gets on screen (device-independent pixels): roughly the size it would have at 150 dpi,
    // but never more than 60 % of the room it has, and never tiny.
    public static double DefaultWidth(PreparedPicture picture, double available) =>
        Math.Max(40, Math.Min(picture.PixelWidth * 96.0 / 150.0, available * 0.6));

    public static Image CreateImage(PreparedPicture picture, double width) => new()
    {
        Source = Decode(picture.Bytes),
        Tag = picture.DataUri,
        Width = Math.Max(16, width),
        Stretch = Stretch.Uniform,
    };

    // A picture already in the report turned by whole quarter turns (clockwise, 1 = right, 3 = left) and/or mirrored
    // left-right. Keeps the format (PNG stays lossless); returns null when the picture cannot be read or would be too big.
    public static PreparedPicture? Transform(Image image, int quarterTurns, bool mirror)
    {
        if (!IsReportPicture(image)) return null;
        try
        {
            var tag = (string)image.Tag;
            var isPng = tag.StartsWith("data:image/png", StringComparison.Ordinal);
            var bytes = Convert.FromBase64String(tag.Substring(tag.IndexOf(',') + 1));
            using var stream = new MemoryStream(bytes);
            BitmapSource result = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];

            if (mirror) result = new TransformedBitmap(result, new ScaleTransform(-1, 1));
            var turns = ((quarterTurns % 4) + 4) % 4;
            if (turns != 0) result = new TransformedBitmap(result, new RotateTransform(90 * turns));
            result.Freeze();

            var data = isPng
                ? Encode(new PngBitmapEncoder(), result)
                : Encode(new JpegBitmapEncoder { QualityLevel = 90 }, result);
            // ReportDocumentGuard.MaxPictureChars is 2,000,000 base64 characters (about 1.5 MB of bytes).
            return data.Length > 1_400_000 ? null : new PreparedPicture(data, isPng, result.PixelWidth, result.PixelHeight);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Warning(ex, "Could not turn a picture");
            return null;
        }
    }

    // Keeps only the given area (in the picture's own pixels) of a picture already in the report. Same format as before
    // (PNG stays lossless, JPEG q90, 1.4 MB cap); null when the picture cannot be read or the area is not inside it.
    public static PreparedPicture? Crop(Image image, Int32Rect area)
    {
        if (!IsReportPicture(image)) return null;
        try
        {
            var tag = (string)image.Tag;
            var isPng = tag.StartsWith("data:image/png", StringComparison.Ordinal);
            var bytes = Convert.FromBase64String(tag.Substring(tag.IndexOf(',') + 1));
            using var stream = new MemoryStream(bytes);
            BitmapSource frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];

            if (area.Width < 1 || area.Height < 1 || area.X < 0 || area.Y < 0
                || area.X + area.Width > frame.PixelWidth || area.Y + area.Height > frame.PixelHeight) return null;

            BitmapSource result = new CroppedBitmap(frame, area);
            result.Freeze();
            var data = isPng
                ? Encode(new PngBitmapEncoder(), result)
                : Encode(new JpegBitmapEncoder { QualityLevel = 90 }, result);
            return data.Length > 1_400_000 ? null : new PreparedPicture(data, isPng, result.PixelWidth, result.PixelHeight);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Warning(ex, "Could not crop a picture");
            return null;
        }
    }

    // Puts new pixels into a picture that is already in the document (turned / mirrored), keeping the same Image
    // element: replacing the element would make Undo bring back an empty placeholder instead of the picture.
    public static bool Apply(Image image, PreparedPicture picture, double width)
    {
        var source = Decode(picture.Bytes);
        if (source is null) return false;
        image.Source = source;
        image.Tag = picture.DataUri;
        image.Width = Math.Max(16, width);
        return true;
    }

    private static BitmapImage? Decode(byte[] bytes)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "A picture in a report could not be decoded");
            return null;
        }
    }

    // True for a picture that belongs to a report (as opposed to some object that came in with a paste).
    public static bool IsReportPicture(Image image) => image.Tag is string tag && ReportDocumentGuard.IsPictureData(tag);

    // No Source at all, or the empty BitmapImage that a copy-and-paste inside the editor leaves behind.
    private static bool NeedsSource(Image image) =>
        image.Source is null || (image.Source is BitmapImage { StreamSource: null, UriSource: null });

    // Puts the Source back on every picture whose bytes are in its Tag (opening a report, or a copy pasted inside it).
    // assignKeys: true only for a document that is not being edited yet (see Remember).
    public static void Rehydrate(DependencyObject root, bool assignKeys = false)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is Image image)
            {
                if (NeedsSource(image) && IsReportPicture(image))
                {
                    var tag = (string)image.Tag;
                    var comma = tag.IndexOf(',');
                    try { image.Source = Decode(Convert.FromBase64String(tag.Substring(comma + 1))); }
                    catch (FormatException) { /* leave it empty */ }
                }
                Remember(image, assignKeys);
            }
            else if (child is DependencyObject node)
            {
                Rehydrate(node, assignKeys);
            }
        }
    }

    // ---- undo support ---------------------------------------------------------------------------------------------
    // Undo / Redo recreate a deleted or re-inserted picture's container from XAML text, which cannot carry the embedded
    // Image: what comes back is an empty placeholder (a Grid). The container's Tag does survive that trip, so every
    // picture's container carries a short key and the document remembers (key -> picture data, width). After an Undo or
    // Redo, Repair puts the pictures back into the placeholders.

    private sealed record Memo(string DataUri, double Width);
    private const string KeyPrefix = "pic:";
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FlowDocument, Dictionary<string, Memo>> Memos = new();

    // Gives the picture's container a key (only when assignKey is true: changing Tag is itself an edit, so it must happen
    // inside the editor's own change, or before the document is shown) and records the current data and width.
    public static void Remember(Image image, bool assignKey)
    {
        if (image.Parent is not InlineUIContainer container || !IsReportPicture(image) || DocumentOf(container) is not { } document) return;
        var key = container.Tag as string;
        if (key is null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal))
        {
            if (!assignKey) return;
            key = KeyPrefix + Guid.NewGuid().ToString("N");
            container.Tag = key;
        }
        Memos.GetOrCreateValue(document)[key] = new Memo((string)image.Tag, double.IsNaN(image.Width) ? 100 : image.Width);
    }

    private static FlowDocument? DocumentOf(DependencyObject node)
    {
        while (node is not null)
        {
            if (node is FlowDocument document) return document;
            node = LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    // Puts the picture back into every placeholder that has a remembered picture; returns how many were put back.
    public static int Repair(FlowDocument document)
    {
        if (!Memos.TryGetValue(document, out var memos)) return 0;
        var count = 0;
        foreach (var container in FindContainers(document).ToList())
        {
            if (container.Tag is not string key || !memos.TryGetValue(key, out var memo)) continue;
            if (container.Child is Image current && IsReportPicture(current)) continue;
            try
            {
                var source = Decode(Convert.FromBase64String(memo.DataUri.Substring(memo.DataUri.IndexOf(',') + 1)));
                if (source is null) continue;
                container.Child = new Image { Source = source, Tag = memo.DataUri, Width = Math.Max(16, memo.Width), Stretch = Stretch.Uniform };
                count++;
            }
            catch (FormatException) { /* damaged data: leave the placeholder */ }
        }
        return count;
    }

    public static IEnumerable<InlineUIContainer> FindContainers(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is InlineUIContainer container) yield return container;
            else if (child is DependencyObject node)
                foreach (var found in FindContainers(node)) yield return found;
        }
    }

    public static IEnumerable<Image> FindPictures(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is Image image) yield return image;
            else if (child is DependencyObject node)
                foreach (var found in FindPictures(node)) yield return found;
        }
    }

    // Keeps every picture inside the text column after the page size or margins have changed
    // (a picture with text wrapped around it may take at most WrapMaxShare of the column).
    public static void ClampWidths(FlowDocument document, double maxWidth)
    {
        foreach (var image in FindPictures(document))
        {
            var max = FloaterOf(image) is null ? maxWidth : maxWidth * WrapMaxShare;
            if (!double.IsNaN(image.Width) && image.Width > max && max > 16)
                image.Width = max;
            SyncFloaterWidth(image);
        }
    }

    // ---- text wrapping ---------------------------------------------------------------------------------------------
    // A picture with text around it sits in a Floater (a small block the text flows around) instead of inline in a line:
    //   Paragraph > Floater(HorizontalAlignment Left/Right, Width) > Paragraph > InlineUIContainer > Image

    public const double WrapMaxShare = 0.6;   // the text next to the picture keeps at least 40 % of the column
    private const double FloaterGap = 12;     // space between the picture and the text

    // The Floater a picture sits in, or null for a picture that is inline in a line of text.
    public static Floater? FloaterOf(Image image) =>
        image.Parent is InlineUIContainer { Parent: Paragraph { Parent: Floater floater } } ? floater : null;

    public static Floater CreateFloater(InlineUIContainer pictureHolder, bool left)
    {
        var floater = new Floater(new Paragraph(pictureHolder) { Margin = new Thickness(0) });
        SetSide(floater, left);
        return floater;
    }

    // True when the Floater is on the physical left of the page.
    public static bool IsLeft(Floater floater) =>
        (floater.HorizontalAlignment == HorizontalAlignment.Right) == (floater.FlowDirection == FlowDirection.RightToLeft);

    // left / right always mean the physical side of the page. In a right-to-left paragraph WPF counts a Floater's
    // alignment from the other edge, so the stored word is mirrored there (call this once the Floater is in the document,
    // so that its FlowDirection is known).
    public static void SetSide(Floater floater, bool left)
    {
        var rtl = floater.FlowDirection == FlowDirection.RightToLeft;
        floater.HorizontalAlignment = left == rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        floater.Margin = left ? new Thickness(0, 2, FloaterGap, 6) : new Thickness(FloaterGap, 2, 0, 6);
    }

    // The Floater is exactly as wide as its picture (plus the gap).
    public static void SyncFloaterWidth(Image image)
    {
        if (FloaterOf(image) is { } floater && !double.IsNaN(image.Width))
            floater.Width = image.Width + floater.Margin.Left + floater.Margin.Right;
    }
}
