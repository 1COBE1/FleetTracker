using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Services;

namespace MAUI.ViewModels;

public partial class RegisterVehicleViewModel : PageViewModel
{
    private readonly VehicleService _vehicleService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlateText))]
    public partial string LicensePlate { get; set; } = string.Empty;

    /// <summary>The plate above the form shows what is typed.</summary>
    public string PlateText => string.IsNullOrWhiteSpace(LicensePlate) ? "SK-0000-AB" : LicensePlate;

    [ObservableProperty]
    public partial string Model { get; set; } = string.Empty;

    public RegisterVehicleViewModel(VehicleService vehicleService)
    {
        _vehicleService = vehicleService;
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        if (string.IsNullOrWhiteSpace(LicensePlate))
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Enter a license plate.", "OK");
            return;
        }
        if (string.IsNullOrWhiteSpace(Model))
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Enter a vehicle model.", "OK");
            return;
        }

        IsLoading = true;
        try
        {
            await _vehicleService.RegisterVehicleAsync(LicensePlate, Model);
            await Shell.Current.DisplayAlertAsync("Success", "Vehicle registered successfully!", "OK");
            LicensePlate = string.Empty;
            Model = string.Empty;
        }
        catch (HttpRequestException ex)
        {
            await Shell.Current.DisplayAlertAsync("Couldn't register the vehicle", ex.Message, "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }
}
