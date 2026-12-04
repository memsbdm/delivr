namespace Delivr.Application.Features.Events;

public sealed record StatisticsFilter(Guid? ProjectId = null, Guid? SourceId = null, Guid? DestinationId = null,
    string? Status = null, DateTimeOffset? From = null, DateTimeOffset? Until = null);
public sealed record StatusCount(string Status, long Count);
public sealed record EventStatistics(long EventCount, long DeliveryCount, long AttemptCount,
    long QueueDepth, double? SuccessRate, double? LatencyP50Ms, double? LatencyP95Ms,
    IReadOnlyList<StatusCount> Statuses);
