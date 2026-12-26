using System.Net.Http.Json;
using System.Text.Json;

namespace MAUI.Services;

public static class ApiResponseExtensions
{
    /// <summary>
    /// Like EnsureSuccessStatusCode, but the exception message is the API's ProblemDetails
    /// text when there is one, so it can be shown to the user.
    /// </summary>
    public static async Task EnsureSuccessOrThrowDetailAsync(this HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        string? detail = null;
        try
        {
            detail = (await response.Content.ReadFromJsonAsync<ProblemResponse>())?.Detail;
        }
        catch (JsonException)
        {
            // Not a ProblemDetails body
        }

        throw new HttpRequestException(
            detail ?? $"The server returned an error ({(int)response.StatusCode}).",
            inner: null,
            response.StatusCode);
    }

    private record ProblemResponse(string? Detail);
}
