using MAUI.Models;
using Microsoft.AspNetCore.SignalR.Client;

namespace MAUI.Services;

public class FleetSignalRService
{
    private readonly HubConnection _connection;
    private readonly SemaphoreSlim _connecting = new(1);

    public event Action<LocationUpdateModel>? OnLocationUpdated;
    public event Action<SafetyAlertModel>? OnSafetyAlert;
    public event Action<TripModel>? OnTripStatusChanged;
    public event Action<StopApproachingModel>? OnStopApproaching;
    public event Action<StopCompletedModel>? OnStopCompleted;
    public event Action<EtaChangedModel>? OnEtaChanged;
    public event Action? OnConnectionChanged;

    public bool IsConnected => _connection.State == HubConnectionState.Connected;

    public FleetSignalRService(string hubUrl)
    {
        _connection = new HubConnectionBuilder()
            .WithUrl(hubUrl)
            .WithAutomaticReconnect()
            .Build();

        _connection.On<LocationUpdateModel>("FleetUpdate", update =>
            OnLocationUpdated?.Invoke(update));

        _connection.On<SafetyAlertModel>("SafetyAlert", alert =>
            OnSafetyAlert?.Invoke(alert));

        _connection.On<TripModel>("TripStatusChanged", trip =>
            OnTripStatusChanged?.Invoke(trip));

        _connection.On<StopApproachingModel>("StopApproaching", model =>
            OnStopApproaching?.Invoke(model));

        _connection.On<StopCompletedModel>("StopCompleted", model =>
            OnStopCompleted?.Invoke(model));

        _connection.On<EtaChangedModel>("EtaChanged", model =>
            OnEtaChanged?.Invoke(model));

        _connection.Reconnecting += _ => ConnectionChangedAsync();
        _connection.Reconnected += _ => ConnectionChangedAsync();
        _connection.Closed += _ => ConnectionChangedAsync();
    }

    // Pages open at the same time, and a connection can only be started once
    public async Task ConnectAsync()
    {
        await _connecting.WaitAsync();
        try
        {
            if (_connection.State != HubConnectionState.Disconnected) return;
            await _connection.StartAsync();
            await ConnectionChangedAsync();
        }
        finally
        {
            _connecting.Release();
        }
    }

    private Task ConnectionChangedAsync()
    {
        OnConnectionChanged?.Invoke();
        return Task.CompletedTask;
    }

    public async Task DisconnectAsync()
    {
        if (IsConnected)
            await _connection.StopAsync();
    }
}
