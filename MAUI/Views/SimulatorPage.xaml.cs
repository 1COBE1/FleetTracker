using MAUI.ViewModels;

namespace MAUI.Views;

public partial class SimulatorPage : ContentPage
{
    private readonly SimulatorViewModel _vm;

    public SimulatorPage(SimulatorViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;

        SimMap.Ready += ShowTrip;
        _vm.OnStopsLoaded += ShowTrip;
        _vm.OnStopReached += () => SimMap.UpdateTrip(_vm.ForMap!);
        _vm.OnPositionChanged += SimMap.Move;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadTripsAsync();
    }

    private void ShowTrip()
    {
        if (_vm.ForMap is { } trip) SimMap.ShowTrip(trip, [], fit: true);
    }
}
