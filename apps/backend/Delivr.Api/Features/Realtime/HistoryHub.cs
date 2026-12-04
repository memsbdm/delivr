using Delivr.Api.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Delivr.Api.Features.Realtime;

public sealed class HistoryHub(CurrentOrganization currentOrganization) : Hub
{
  public async Task Subscribe()
  {
    var request = Context.GetHttpContext()!.Request;
    if (request.Headers.Origin.Count > 0 &&
        (!Uri.TryCreate(request.Headers.Origin.ToString(), UriKind.Absolute, out var origin)
          || !string.Equals(origin.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase)))
    {
      Context.Abort();
      throw new HubException("Origin unavailable.");
    }
    // Never accept a group or Organization identifier supplied by the browser.
    var organizationId = await currentOrganization.GetOrganizationId(Context.User, Context.ConnectionAborted);
    if (organizationId is null)
    {
      Context.Abort();
      throw new HubException("Session unavailable.");
    }

    if (Context.Items.TryGetValue("organization", out var previous) && previous is Guid previousId)
      await Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(previousId), Context.ConnectionAborted);
    await Groups.AddToGroupAsync(Context.ConnectionId, Group(organizationId.Value), Context.ConnectionAborted);
    Context.Items["organization"] = organizationId.Value;
  }

  internal static string Group(Guid organizationId) => $"organization:{organizationId}";
}
