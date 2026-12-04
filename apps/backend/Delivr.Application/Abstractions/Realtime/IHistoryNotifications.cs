namespace Delivr.Application.Abstractions.Realtime;

public interface IHistoryNotifications
{
  Task Changed(Guid organizationId, Guid? eventId, CancellationToken cancellationToken);
  Task Resynchronize(CancellationToken cancellationToken);
}
