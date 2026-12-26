using System.Globalization;
using System.Text.Json;
using MAUI.Models;
using MAUI.ViewModels;

namespace MAUI.Views;

public partial class MainPage : ContentPage
{
    private readonly FleetMapViewModel _vm;
    private bool _isActive;
    private bool _isMapReady;

    public MainPage(FleetMapViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;

        _vm.OnVehicleUpdated += UpdateVehicleOnMap;

        FleetMapWebView.Navigated += OnMapNavigated;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isActive = true;

        await _vm.LoadVehiclesAsync();
        await PushAllVehiclesToMapAsync();
    }

    protected override void OnDisappearing()
    {
        _isActive = false;
        base.OnDisappearing();
    }

    private async void OnMapNavigated(object? sender, WebNavigatedEventArgs e)
    {
        _isMapReady = true;

        // The vehicles may have loaded before the map did
        await PushAllVehiclesToMapAsync();
    }

    private async void UpdateVehicleOnMap(VehicleModel vehicle)
        => await PushVehicleToMapAsync(vehicle);

    private async Task PushAllVehiclesToMapAsync()
    {
        foreach (var vehicle in _vm.Vehicles.ToList())
            await PushVehicleToMapAsync(vehicle);
    }

    private async Task PushVehicleToMapAsync(VehicleModel vehicle)
    {
        if (!_isActive || !_isMapReady || !vehicle.HasPosition) return;

        // JavaScript needs "41.99", even where the system writes "41,99"
        var js = string.Create(CultureInfo.InvariantCulture,
            $"updateVehicle('{vehicle.VehicleId}', {vehicle.Latitude}, {vehicle.Longitude}, {JsonSerializer.Serialize(vehicle.VehicleName)}, {vehicle.Speed ?? 0});");

        await MainThread.InvokeOnMainThreadAsync(() => FleetMapWebView.EvaluateJavaScriptAsync(js));
    }
}
