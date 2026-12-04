using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using OneOf;

namespace Delivr.Application.Features.Events;

public sealed class GetEventStatisticsHandler(ICurrentOrganization currentOrganization, IEventRepository events)
{
  public async Task<OneOf<EventStatistics, OrganizationAccessDenied, InvalidHistoryFilter>> Handle(
      StatisticsFilter filter, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (filter.From > filter.Until || filter.Status is not null and not
        ("Pending" or "Processing" or "Retrying" or "Paused" or "Delivered" or "Failed"))
      return new InvalidHistoryFilter("Use a valid UTC period and a supported Delivery status.");
    return await events.GetStatistics(organizationId.Value, filter, cancellationToken);
  }
}
