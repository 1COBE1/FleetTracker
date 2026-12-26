namespace FleetTracker.Domain.Exceptions;

/// <summary>The trip or vehicle a request refers to does not exist.</summary>
public class EntityNotFoundException(string message) : Exception(message);

/// <summary>The request is valid but breaks a fleet rule, such as ending a trip twice.</summary>
public class FleetRuleException(string message) : Exception(message);

/// <summary>Another request saved to the same stream first, so this one was based on old state.</summary>
public class ConcurrencyException(string streamId, Exception inner)
    : Exception($"{streamId} was changed by another request at the same time. Try again.", inner);
