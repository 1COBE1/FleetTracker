using MAUI.Controls;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;

namespace MAUI.WinUI;

/// <summary>
/// The TitleBar of MAUI leaves out the corner with the back and menu buttons, where Windows shows its own color.
/// This makes it part of the sign too. It also tells the controls that Windows draws itself, such as the arrow of a
/// list, whether it is day or night: MAUI only does that for its own.
/// </summary>
public static class SignTitleBar
{
    public static void FollowTheme(this Window window)
    {
        window.HandlerChanged += (_, _) => Paint(window);
        Application.Current!.RequestedThemeChanged += (_, _) => Paint(window);
    }

    private static void Paint(Window window)
    {
        if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window { Content: Panel panel }) return;
        var isNight = Application.Current!.RequestedTheme == AppTheme.Dark;
        panel.Background = Palette.Get(isNight ? "SignNight" : "Sign").ToPlatform();
        panel.RequestedTheme = isNight ? Microsoft.UI.Xaml.ElementTheme.Dark : Microsoft.UI.Xaml.ElementTheme.Light;
    }
}
