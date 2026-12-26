using FleetTracker.Driving;
using MAUI.Controls;
using MAUI.Services;

namespace MAUI;

public partial class AppShell : Shell
{
    private readonly DriveTracker _tracker;

    public AppShell(DriveTracker tracker)
    {
        InitializeComponent();
        _tracker = tracker;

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
        Routing.RegisterRoute("drive", typeof(Views.DrivePage));
    }

    private void OnThemeClicked(object? sender, EventArgs e)
    {
        ((App)Application.Current!).SwitchTheme();
        FlyoutIsPresented = false;
    }

    private async void OnServerClicked(object? sender, EventArgs e)
    {
        FlyoutIsPresented = false;

        // What is saved on this phone belongs to a trip on the current server
        if (_tracker.Current is not null || _tracker.Unsent > 0)
        {
            await DisplayAlertAsync("Server address", "You can change it when your trip has ended and everything is sent.", "OK");
            return;
        }

        var address = await DisplayPromptAsync("Server address", "Where the FleetTracker API runs, for example http://192.168.1.20:5108",
            initialValue: ServerAddress.Current, keyboard: Keyboard.Url);
        if (address is null || address == ServerAddress.Current) return;

        await DisplayAlertAsync("Server address", ServerAddress.TrySave(address)
            ? "Close the app and open it again to use this address."
            : "That is not an address. It has to begin with http:// or https://.", "OK");
    }
}
