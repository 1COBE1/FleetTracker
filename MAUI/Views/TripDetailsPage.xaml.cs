using MAUI.ViewModels;

namespace MAUI.Views;

public partial class TripDetailsPage : ContentPage, IQueryAttributable
{
    private readonly TripDetailsViewModel _vm;

    public TripDetailsPage(TripDetailsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;

        TripMap.Ready += ShowTrip;
        _vm.OnTripLoaded += ShowTrip;
        _vm.OnTripUpdated += () => TripMap.UpdateTrip(_vm.ForMap!);
        _vm.OnVehicleMoved += TripMap.Move;
    }

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("tripId", out var value) && Guid.TryParse(value?.ToString(), out var tripId))
            await _vm.LoadTripAsync(tripId);
    }

    private void ShowTrip()
    {
        if (_vm.ForMap is { } trip) TripMap.ShowTrip(trip, _vm.Route, fit: true);
    }
}
