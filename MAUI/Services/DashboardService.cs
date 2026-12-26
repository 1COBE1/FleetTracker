using System.Net.Http.Json;
using MAUI.Models;

namespace MAUI.Services;

/// <summary>What the web dashboard shows, for the live fleet page.</summary>
public class DashboardService(HttpClient http)
{
    /// <summary>The trips that are under way, with their stops and alerts.</summary>
    public async Task<List<TripModel>> GetTripsUnderWayAsync()
        => await http.GetFromJsonAsync<List<TripModel>>($"/api/dashboard/timeline?since={DateTime.UtcNow:O}") ?? [];

    public async Task<FleetSummaryModel> GetTodayAsync()
        => await http.GetFromJsonAsync<FleetSummaryModel>($"/api/dashboard/summary?since={DateTime.Today.ToUniversalTime():O}") ?? new();
}
