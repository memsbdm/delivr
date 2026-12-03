using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using OneOf;

namespace Delivr.Application.Features.Events;

public sealed class GetEventHandler(ICurrentOrganization currentOrganization, IEventRepository events)
{
  public async Task<OneOf<EventDetail, EventNotFound, OrganizationAccessDenied>> Handle(Guid eventId, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    var detail = await events.Get(organizationId.Value, eventId, cancellationToken);
    return detail is null ? new EventNotFound() : detail;
  }
}
