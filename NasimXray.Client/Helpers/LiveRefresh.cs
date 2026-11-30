using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NasimXray.Client.Helpers;

// Keeps a list screen up to date while it is open: changes made on another PC (or by another user) show up within a few
// seconds without clicking away and back. A screen attaches a "quiet refresh" that is run on a timer; the timer only
// works while the screen is visible, the window is the active one, and the user is not in the middle of something
// (a menu, a drop-down or a scroll-bar drag holds the mouse). A refresh never shows an error and leaves the grid alone
// (so the scroll position and the selected row stay put) when nothing changed.
public static class LiveRefresh
{
    // view: the screen; refresh: loads the data in "quiet" mode; seconds: how often to look for changes.
    public static void Attach(FrameworkElement view, Func<Task> refresh, int seconds = 10)
    {
        var busy = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += async (_, _) =>
        {
            if (busy || !CanRefreshNow(view)) return;
            busy = true;
            try { await refresh(); }
            catch (Exception) { /* a refresh in the background never bothers the user */ }
            finally { busy = false; }
        };

        view.Loaded += (_, _) => timer.Start();
        view.Unloaded += (_, _) => timer.Stop();
        if (view.IsLoaded) timer.Start();
    }

    // Only for automated tests that run in a window that never becomes the active one.
    public static bool RequireActiveWindow { get; set; } = true;

    // The screen is shown in the active window and nothing is holding the mouse (menu, drop-down, scroll-bar drag).
    public static bool CanRefreshNow(FrameworkElement view) =>
        view.IsLoaded && view.IsVisible
        && (!RequireActiveWindow || Window.GetWindow(view) is { IsActive: true })
        && Mouse.Captured is null;

    // Puts the items into the list. With keepView, nothing happens when the items are identical to what is shown, and
    // otherwise the selected row and the scroll position are kept. Returns true when the list was replaced.
    public static bool SetItems<T>(ItemsControl list, IReadOnlyList<T> items, Func<T, object?> key, bool keepView)
    {
        if (!keepView)
        {
            list.ItemsSource = items;
            return true;
        }

        if (list.ItemsSource is IEnumerable<T> current && Same(current, items)) return false;

        var selectedKey = list is Selector { SelectedItem: T selected } ? key(selected) : null;
        var scroll = FindScrollViewer(list);
        var offset = scroll?.VerticalOffset ?? 0;

        list.ItemsSource = items;

        if (selectedKey is not null && list is Selector selector)
            selector.SelectedItem = items.FirstOrDefault(i => Equals(key(i), selectedKey));

        if (offset > 0)
            list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                list.UpdateLayout();
                FindScrollViewer(list)?.ScrollToVerticalOffset(offset);
            }));
        return true;
    }

    private static bool Same<T>(IEnumerable<T> a, IEnumerable<T> b)
    {
        try { return JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b); }
        catch (Exception) { return false; }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer own) return own;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }
}
