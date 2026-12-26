namespace FleetTracker.Domain.Exceptions;

/// <summary>The trip or vehicle a request refers to does not exist.</summary>
public class EntityNotFoundException(string message) : Exception(message);

/// <summary>The request is valid but breaks a fleet rule, such as ending a trip twice.</summary>
public class FleetRuleException(string message) : Exception(message);
