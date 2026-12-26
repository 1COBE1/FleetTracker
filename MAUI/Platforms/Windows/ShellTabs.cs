using System.Collections;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace MAUI.WinUI;

/// <summary>
/// Another entry of the menu gets the tabs of the previous one, and MAUI leaves the first of them selected.
/// Coming back from Vehicles to Start would then mark Live Fleet. This selects the tab of the page that is open.
/// </summary>
public static class ShellTabs
{
    public static void SelectOnlyTheOpenOne()
        => ShellItemHandler.Mapper.AppendToMapping(nameof(ShellItem.CurrentItem), (handler, item) =>
        {
            // At low priority, so that it comes after the layout: before that, the new tabs don't exist on the screen
            if (handler.PlatformView is NavigationView tabs)
                tabs.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => Select(tabs, item));
        });

    private static void Select(NavigationView tabs, ShellItem item)
    {
        if (tabs.MenuItemsSource is not IList all) return;
        var open = item.Items.IndexOf(item.CurrentItem);
        if (open < 0 || open >= all.Count) return;

        for (var i = 0; i < all.Count; i++)
            if (tabs.ContainerFromMenuItem(all[i]) is NavigationViewItem tab) tab.IsSelected = i == open;
        tabs.SelectedItem = all[open];
    }
}
