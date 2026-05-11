using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOpt.App.Behaviors;

/// <summary>
/// Global mouse-wheel router. Hooked once on <see cref="Window.PreviewMouseWheel"/> at startup, it walks
/// the visual tree up from the wheel-event source and scrolls the nearest <see cref="ScrollViewer"/> that
/// still has slack in the wheel direction.
/// </summary>
/// <remarks>
/// Why we need this: WPF's default routing relies on every container in the path forwarding
/// <c>MouseWheel</c> events all the way to the ancestor ScrollViewer. In practice, controls in third-party
/// libraries (WPF-UI's NavigationView frame, the templated content host inside our cards) sometimes mark
/// the event handled or absorb it through hit-test interactions, so the surrounding page won't scroll.
///
/// This router fixes that uniformly:
/// <list type="number">
///   <item>It listens at the <see cref="UIElement.PreviewMouseWheelEvent"/> on the window — tunneling, top-down.</item>
///   <item>It walks up from <c>e.OriginalSource</c> through the visual tree.</item>
///   <item>Stops at the first <see cref="ScrollViewer"/> that <em>can</em> scroll further in the wheel direction.</item>
///   <item>If found, performs the scroll and marks the event handled so inner controls won't double-handle it.</item>
///   <item>If no scrollable ancestor exists (e.g. the page fits on screen), the event is left alone and any
///         specific control behaviors still apply.</item>
/// </list>
///
/// This also gives us proper nested-scroll behavior: an inner ScrollViewer (e.g. the deltas list on the
/// Generator page) scrolls first. Once it hits its edge, the next wheel notch finds the next ancestor that
/// can scroll, which is typically the page-level ScrollViewer.
/// </remarks>
public static class MouseWheelRouter
{
    /// <summary>Call once on the main window <em>after</em> it loads.</summary>
    public static void Attach(Window window)
    {
        // Use PreviewMouseWheel (tunneling) so we win over any bubble-phase Handled=true downstream.
        window.PreviewMouseWheel += OnPreviewMouseWheel;
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled) return;
        if (e.OriginalSource is not DependencyObject source) return;

        var current = source;
        while (current is not null)
        {
            if (current is ScrollViewer sv && sv.IsEnabled && CanScrollInDirection(sv, e.Delta))
            {
                // Pixels per wheel notch — match the OS "Lines to scroll" preference + WPF default line height (16 px).
                var pixelsPerNotch = SystemParameters.WheelScrollLines * 16.0;
                var deltaPixels = e.Delta / 120.0 * pixelsPerNotch;

                sv.ScrollToVerticalOffset(sv.VerticalOffset - deltaPixels);
                e.Handled = true;
                return;
            }
            current = GetVisualOrLogicalParent(current);
        }
    }

    /// <summary>True if this ScrollViewer still has room to move in the wheel direction.</summary>
    private static bool CanScrollInDirection(ScrollViewer sv, int delta)
    {
        if (sv.ScrollableHeight <= 0) return false;
        const double Epsilon = 0.5;
        if (delta > 0) return sv.VerticalOffset > Epsilon;                              // wheel up   = scroll up
        if (delta < 0) return sv.VerticalOffset < sv.ScrollableHeight - Epsilon;        // wheel down = scroll down
        return false;
    }

    /// <summary>
    /// Visual-tree first, with a logical-tree fallback. Logical fallback also handles the case where
    /// <paramref name="d"/> is a <see cref="System.Windows.Documents.TextElement"/> (Run / Span / Hyperlink) —
    /// those live only in the logical tree and <see cref="VisualTreeHelper.GetParent"/> throws on them.
    /// </summary>
    private static DependencyObject? GetVisualOrLogicalParent(DependencyObject d)
    {
        // VisualTreeHelper requires Visual / Visual3D — anything else (ContentElement, FrameworkContentElement)
        // would throw "not a Visual or Visual3D".
        if (d is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var visual = VisualTreeHelper.GetParent(d);
            if (visual is not null) return visual;
        }
        return LogicalTreeHelper.GetParent(d);
    }
}
