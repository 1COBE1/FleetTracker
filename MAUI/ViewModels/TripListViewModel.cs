using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Models;
using MAUI.Services;

namespace MAUI.ViewModels;

public partial class TripListViewModel : PageViewModel, IDisposable
{
    private readonly TripService _tripService;
    private readonly FleetSignalRService _signalR;

    [ObservableProperty]
    public partial ObservableCollection<TripModel> ActiveTrips { get; set; } = [];

    public TripListViewModel(TripService tripService, FleetSignalRService signalR)
    {
        _tripService = tripService;
        _signalR = signalR;

        _signalR.OnTripStatusChanged += OnTripStatusChanged;
    }

    [RelayCommand]
    public Task LoadTripsAsync() => LoadAsync(async () =>
    {
        ActiveTrips = new(await _tripService.GetActiveTripsAsync());
        if (ActiveTrips.Count == 0) Message = "Nobody is on the road. Start a trip to see it here.";
        await _signalR.ConnectAsync();
    });

    private void OnTripStatusChanged(TripModel trip) => MainThread.BeginInvokeOnMainThread(() =>
    {
        var existing = ActiveTrips.FirstOrDefault(t => t.TripId == trip.TripId);
        if (existing is not null) ActiveTrips[ActiveTrips.IndexOf(existing)] = trip;
        else ActiveTrips.Add(trip);
        Message = string.Empty;
    });

    public void Dispose() => _signalR.OnTripStatusChanged -= OnTripStatusChanged;
}
