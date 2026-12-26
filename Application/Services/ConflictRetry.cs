using FleetTracker.Domain.Exceptions;

namespace FleetTracker.Application.Services;

internal static class ConflictRetry
{
    private const int MaxAttempts = 5;

    /// <summary>
    /// Runs load, decide and save again when another request saved first. The rules are checked
    /// against the new state each time, so a retry can still end in a <see cref="FleetRuleException"/>.
    /// </summary>
    public static async Task RunAsync(Func<Task> loadDecideSave)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await loadDecideSave();
                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                await Task.Delay(Random.Shared.Next(5, 25) * attempt);
            }
        }
    }
}
