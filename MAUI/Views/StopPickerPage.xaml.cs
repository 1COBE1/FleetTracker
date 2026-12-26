using MAUI.Models;
using MAUI.Services;

namespace MAUI.Views;

public partial class StopPickerPage : ContentPage, IQueryAttributable
{
    private readonly StopPickerService _stopPickerService;
    private PickedPlace? _place;

    public StopPickerPage(StopPickerService stopPickerService)
    {
        InitializeComponent();
        _stopPickerService = stopPickerService;

        PickerMap.Ready += () => PickerMap.PickPlace(Mark.Number);
        PickerMap.PlacePicked += OnPlacePicked;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("number", out var number)) Mark.Number = int.Parse(number.ToString()!);
        if (query.TryGetValue("name", out var name)) NameLabel.Text = Uri.UnescapeDataString(name.ToString()!);
    }

    private void OnPlacePicked(PickedPlace place)
    {
        _place = place;
        AddressLabel.Text = place.Address ?? "Looking up the address…";
        UseButton.IsEnabled = true;
    }

    private async void OnUseClicked(object? sender, EventArgs e)
    {
        if (_place is null) return;
        _stopPickerService.NotifyLocationPicked(
            _place.Latitude, _place.Longitude, _place.Address ?? $"{_place.Latitude:F5}, {_place.Longitude:F5}");
        await Shell.Current.GoToAsync("..");
    }
}
