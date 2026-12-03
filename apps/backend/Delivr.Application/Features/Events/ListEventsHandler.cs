using System.Globalization;
using System.Text;
using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Persistence;
using OneOf;

namespace Delivr.Application.Features.Events;

public sealed class ListEventsHandler(ICurrentOrganization currentOrganization, IEventRepository events)
{
  public async Task<OneOf<EventPage, OrganizationAccessDenied, InvalidHistoryFilter>> Handle(
      HistoryFilter filter, string? cursor, CancellationToken cancellationToken)
  {
    var organizationId = await currentOrganization.GetOrganizationId(cancellationToken);
    if (!organizationId.HasValue) return new OrganizationAccessDenied();
    if (filter.Limit is < 1 or > 100 || filter.From > filter.Until
        || (filter.Status is not null and not ("Pending" or "Processing" or "Retrying" or "Delivered" or "Failed")))
      return new InvalidHistoryFilter("Use a limit of 1–100, a valid period, and a supported Delivery status.");
    if (cursor is not null)
    {
      try
      {
        if (cursor.Length > 200) return new InvalidHistoryFilter("Invalid cursor.");
        var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
        if (parts.Length != 2 || !DateTimeOffset.TryParseExact(parts[0], "O", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time) || !Guid.TryParse(parts[1], out var id))
          return new InvalidHistoryFilter("Invalid cursor.");
        filter = filter with { BeforeTime = time.ToUniversalTime(), BeforeId = id };
      }
      catch (FormatException) { return new InvalidHistoryFilter("Invalid cursor."); }
    }
    var rows = await events.List(organizationId.Value, filter, cancellationToken);
    var items = rows.Take(filter.Limit).ToArray();
    var next = rows.Count > filter.Limit
        ? Convert.ToBase64String(Encoding.UTF8.GetBytes($"{items[^1].ReceivedAt:O}|{items[^1].Id}")) : null;
    return new EventPage(items, next);
  }
}
