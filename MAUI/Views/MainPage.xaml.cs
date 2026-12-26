using MAUI.ViewModels;

namespace MAUI.Views;

public partial class MainPage : ContentPage
{
    private readonly FleetMapViewModel _vm;
    private bool _isActive;

    public MainPage(FleetMapViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;

        FleetMap.Ready += ShowVehicles;
        FleetMap.VehicleSelected += _vm.Select;
        _vm.OnVehiclesLoaded += ShowVehicles;
        _vm.OnTripUpdated += FleetMap.UpdateVehicle;
        _vm.OnRouteLoaded += (vehicle, route) => FleetMap.ShowRoute(vehicle.VehicleId, route);
        _vm.OnAlert += FleetMap.ShowAlert;
        _vm.OnVehicleMoved += (vehicle, position) =>
        {
            if (_isActive) FleetMap.Move(vehicle.VehicleId, position);      // appearing draws them all again
        };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(_vm.Selected) && _vm.Selected is null) FleetMap.ClearSelection();
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isActive = true;
        await _vm.LoadVehiclesAsync();
    }

    protected override void OnDisappearing()
    {
        _isActive = false;
        base.OnDisappearing();
    }

    private void ShowVehicles() => FleetMap.ShowVehicles(_vm.Vehicles.Where(v => v.HasPosition));
}
