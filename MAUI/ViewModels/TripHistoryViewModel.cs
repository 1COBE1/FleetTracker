using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Models;
using MAUI.Services;

namespace MAUI.ViewModels;

public partial class TripHistoryViewModel(TripService tripService) : PageViewModel
{
    [ObservableProperty]
    public partial ObservableCollection<TripModel> CompletedTrips { get; set; } = [];

    [RelayCommand]
    public Task LoadTripsAsync() => LoadAsync(async () =>
    {
        CompletedTrips = new(await tripService.GetCompletedTripsAsync());
        if (CompletedTrips.Count == 0) Message = "No finished trips yet. They appear here, ready to be replayed.";
    });
}
