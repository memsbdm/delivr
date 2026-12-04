using Delivr.Application.Features.Events;
using OneOf;

namespace Delivr.Application.Abstractions.Persistence;

public interface IEventRepository
{
  Task<int> DeleteExpired(CancellationToken cancellationToken);
  Task<OneOf<AcceptedEvent, SourceNotFound, Features.Demo.DemoRateLimited>> Ingest(IngestEventCommand command, CancellationToken cancellationToken);
  Task<IReadOnlyList<EventSummary>> List(Guid organizationId, HistoryFilter filter, CancellationToken cancellationToken);
  Task<EventDetail?> Get(Guid organizationId, Guid eventId, CancellationToken cancellationToken);
  Task<EventStatistics> GetStatistics(Guid organizationId, StatisticsFilter filter, CancellationToken cancellationToken);
}
