using System.Net;
using System.Net.Http.Json;

namespace FleetTracker.Driving;

public enum SendResult
{
    Done,           // the server has everything
    NoConnection,   // try again later
    TripIsOver      // the server takes nothing more for this trip
}

/// <summary>Brings the server up to date with what is in the <see cref="DriveStore"/>.</summary>
public class DriveSender(HttpClient http, DriveStore store)
{
    public const int BatchSize = 100;

    /// <summary>
    /// Sends the positions, oldest first, and then the end of the trip if there is one. When an answer gets lost
    /// the same batch goes out again; the server skips what it has.
    /// </summary>
    public async Task<SendResult> SendAsync(PendingDrive drive)
    {
        while (store.GetUnsent(drive.TripId, BatchSize) is { Count: > 0 } batch)
        {
            var result = await PostAsync("api/location/batch", new
            {
                drive.TripId,
                drive.VehicleId,
                Locations = batch.Select(p => p.Position).Select(p => new { p.Latitude, p.Longitude, p.Speed, p.Heading, p.MeasuredAt })
            });
            if (result != SendResult.Done) return result;
            store.MarkSent(drive.TripId, batch[^1].Id);
        }

        return drive.EndedAt is { } endedAt
            ? await PostAsync($"api/trips/{drive.TripId}/end", new { endedAt })
            : SendResult.Done;
    }

    private async Task<SendResult> PostAsync(string path, object body)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(path, body);

            // It has ended, or doesn't exist
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound) return SendResult.TripIsOver;

            return response.IsSuccessStatusCode ? SendResult.Done : SendResult.NoConnection;
        }
        catch (Exception)
        {
            // Platforms throw exceptions of their own when a network disappears. Whatever it was, the positions
            // are still in the store, and giving up here would mean that nothing is ever sent again.
            return SendResult.NoConnection;
        }
    }
}
