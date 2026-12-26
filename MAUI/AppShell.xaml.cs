using MAUI.Controls;

namespace MAUI;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // On Windows the tabs are at the top, so they belong to the sign
        if (OperatingSystem.IsWindows())
        {
            this.Paint(TabBarBackgroundColorProperty, "Sign");
            SetTabBarForegroundColor(this, Palette.Get("OnSign"));
            SetTabBarTitleColor(this, Palette.Get("OnSign"));
            SetTabBarUnselectedColor(this, Palette.Get("OnSignMute"));

            // Windows leaves the menu black when only its color is set
            this.SetAppTheme<Brush>(FlyoutBackgroundProperty, Palette.Get("Panel"), Palette.Get("PanelNight"));
        }

        // Detail pages — not in TabBar, navigated to programmatically
        Routing.RegisterRoute("tripdetails", typeof(Views.TripDetailsPage));
        Routing.RegisterRoute("stoppicker", typeof(Views.StopPickerPage));
        Routing.RegisterRoute("tripreplay", typeof(Views.TripReplayPage));
    }

    private void OnThemeClicked(object? sender, EventArgs e)
    {
        ((App)Application.Current!).SwitchTheme();
        FlyoutIsPresented = false;
    }
}
