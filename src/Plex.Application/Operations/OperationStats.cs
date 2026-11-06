namespace Plex.Application.Operations;

/// <summary>
/// Aggregated operational metrics and execution health indicators.
/// </summary>
public sealed record OperationStats(
    int TotalCount,
    int QueuedCount,
    int RunningCount,
    int SucceededCount,
    int FailedCount,
    double SuccessRatePercentage);
