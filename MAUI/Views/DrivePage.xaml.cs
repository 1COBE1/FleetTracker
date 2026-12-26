using MAUI.ViewModels;

namespace MAUI.Views;

public partial class DrivePage : ContentPage
{
    private readonly DriveViewModel _vm;
    private readonly IDispatcherTimer _timer;

    public DrivePage(DriveViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;

        // The GPS doesn't tell when it loses its signal, so look now and then
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(5);
        _timer.Tick += (_, _) => _vm.Refresh();

        DriveMap.Ready += ShowTrip;
        _vm.OnMoved += (vehicleId, position) =>
        {
            DriveMap.Move(vehicleId, position);
            if (_vm.Route.Count == 1) DriveMap.Follow(vehicleId);
        };
        _vm.OnStopDone += () =>
        {
            if (_vm.ForMap is { } trip) DriveMap.UpdateTrip(trip);
        };
    }

    private void ShowTrip()
    {
        if (_vm.ForMap is not { } trip) return;
        var route = _vm.Route;
        DriveMap.ShowTrip(trip, route, fit: true);
        if (route.Count > 0) DriveMap.Follow(trip.VehicleId);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        DeviceDisplay.Current.KeepScreenOn = true;
        _vm.Open();
        _timer.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        DeviceDisplay.Current.KeepScreenOn = false;
        _vm.Close();
        _timer.Stop();
    }
}
