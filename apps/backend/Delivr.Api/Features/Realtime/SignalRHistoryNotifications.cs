using Delivr.Application.Abstractions.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace Delivr.Api.Features.Realtime;

public sealed class SignalRHistoryNotifications(IHubContext<HistoryHub> hub) : IHistoryNotifications
{
  public Task Changed(Guid organizationId, Guid? eventId, CancellationToken cancellationToken) =>
      hub.Clients.Group(HistoryHub.Group(organizationId))
          .SendAsync("HistoryChanged", new { eventId }, cancellationToken);

  // No tenant data: every client rereads only its own authorized HTTP resources.
  public Task Resynchronize(CancellationToken cancellationToken) =>
      hub.Clients.All.SendAsync("Resynchronize", cancellationToken);
}
