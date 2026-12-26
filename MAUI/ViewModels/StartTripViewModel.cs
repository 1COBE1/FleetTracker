using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Models;
using MAUI.Services;
using System.Collections.ObjectModel;

namespace MAUI.ViewModels;

public partial class StartTripViewModel : PageViewModel
{
    private readonly TripService _tripService;
    private readonly VehicleService _vehicleService;
    private readonly StopPickerService _stopPickerService;

    [ObservableProperty]
    public partial ObservableCollection<VehicleModel> Vehicles { get; set; } = [];

    [ObservableProperty]
    public partial VehicleModel? SelectedVehicle { get; set; }

    [ObservableProperty]
    public partial string DriverName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewStopName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ObservableCollection<StopInputModel> Stops { get; set; } = [];

    public StartTripViewModel(TripService tripService, VehicleService vehicleService, StopPickerService stopPickerService)
    {
        _tripService = tripService;
        _vehicleService = vehicleService;
        _stopPickerService = stopPickerService;

        _stopPickerService.OnLocationPicked += OnLocationPicked;
    }

    [RelayCommand]
    public Task LoadVehiclesAsync() => LoadAsync(async () =>
    {
        var chosen = SelectedVehicle?.VehicleId;
        Vehicles = new(await _vehicleService.GetAllAsync());
        SelectedVehicle = Vehicles.FirstOrDefault(v => v.VehicleId == chosen);
    });

    [RelayCommand]
    private async Task PickStopLocationAsync()
    {
        if (string.IsNullOrWhiteSpace(NewStopName))
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Enter a stop name before picking a location.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"stoppicker?number={Stops.Count + 1}&name={Uri.EscapeDataString(NewStopName)}");
    }

    [RelayCommand]
    private void RemoveStop(StopInputModel stop)
    {
        Stops.Remove(stop);
        for (var i = 0; i < Stops.Count; i++) Stops[i].Number = i + 1;
    }

    [RelayCommand]
    private async Task StartTripAsync()
    {
        if (SelectedVehicle is null)
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Select a vehicle.", "OK");
            return;
        }
        if (string.IsNullOrWhiteSpace(DriverName))
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Enter a driver name.", "OK");
            return;
        }
        if (Stops.Count == 0)
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Add at least one stop.", "OK");
            return;
        }

        IsLoading = true;
        try
        {
            var tripId = await _tripService.StartTripAsync(
                SelectedVehicle.VehicleId,
                SelectedVehicle.VehicleName,
                DriverName,
                Stops.ToList());

            await Shell.Current.DisplayAlertAsync("Success", "Trip started!", "OK");
            await Shell.Current.GoToAsync($"tripdetails?tripId={tripId}");
        }
        catch (HttpRequestException ex)
        {
            await Shell.Current.DisplayAlertAsync("Couldn't start the trip", ex.Message, "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void OnLocationPicked(double latitude, double longitude, string address)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Stops.Add(new StopInputModel
            {
                Number = Stops.Count + 1,
                Name = NewStopName,
                Address = address,
                Latitude = latitude,
                Longitude = longitude
            });
            NewStopName = string.Empty;
        });
    }
}
