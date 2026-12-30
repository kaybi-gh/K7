using Android.Views;
using Android.Views.Accessibility;
using AView = Android.Views.View;

namespace K7.Clients.MAUI.Platforms.Android;

/// <summary>
/// Any enabled accessibility service makes the WebView describe the whole page at each change,
/// about half a second per media page on a TV box. A button remapper is such a service and
/// only wants the keys: the page is described to services only while a screen reader explores it.
/// </summary>
internal sealed class TvAccessibilityTree : Java.Lang.Object, AccessibilityManager.ITouchExplorationStateChangeListener
{
    private readonly WeakReference<AView> _view;

    private TvAccessibilityTree(AView view) => _view = new WeakReference<AView>(view);

    public static void Attach(AView view)
    {
        if (view.Context?.GetSystemService(global::Android.Content.Context.AccessibilityService) is not AccessibilityManager manager)
            return;

        var listener = new TvAccessibilityTree(view);
        listener.OnTouchExplorationStateChanged(manager.IsTouchExplorationEnabled);
        manager.AddTouchExplorationStateChangeListener(listener);
    }

    public void OnTouchExplorationStateChanged(bool enabled)
    {
        if (_view.TryGetTarget(out var view))
            view.ImportantForAccessibility = enabled ? ImportantForAccessibility.Auto : ImportantForAccessibility.NoHideDescendants;
    }
}
