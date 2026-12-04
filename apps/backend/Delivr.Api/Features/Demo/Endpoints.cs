using System.Security.Claims;
using Delivr.Application.Features.Demo;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Delivr.Api.Features.Demo;

public static class Endpoints
{
  public const string SessionClaim = "delivr:demo";
  public sealed record ModeRequest(string Mode);

  public static void MapDemoEndpoints(this IEndpointRouteBuilder endpoints)
  {
    var demo = endpoints.MapGroup("/demo").WithTags("Demo");
    demo.MapPost("/session", (HttpContext context, DemoSessionHandler handler, CancellationToken ct) => Start(context, handler, false, ct))
        .AllowAnonymous().WithName("StartDemoSession").Produces<DemoState>().Produces(403).ProducesProblem(429).ProducesProblem(503);
    demo.MapPost("/reset", (HttpContext context, DemoSessionHandler handler, CancellationToken ct) => Start(context, handler, true, ct))
        .RequireAuthorization().WithName("ResetDemoSession").Produces<DemoState>().Produces(403).ProducesProblem(429).ProducesProblem(503);
    demo.MapGet("/session", async (HttpContext context, DemoSessionHandler handler, CancellationToken ct) =>
        SessionId(context.User) is { } id && await handler.Get(id, ct) is { } state ? Results.Ok(state) : Results.Unauthorized())
        .RequireAuthorization().WithName("GetDemoSession").Produces<DemoState>().Produces(401);
    demo.MapPut("/simulator", async (ModeRequest request, HttpContext context, DemoSessionHandler handler, CancellationToken ct) =>
    {
      if (!SameOrigin(context) || SessionId(context.User) is not { } id) return Results.Forbid();
      var result = await handler.SetMode(id, request.Mode, ct);
      return result.Match<IResult>(updated => updated ? Results.NoContent() : Results.Unauthorized(),
          _ => Results.Problem(statusCode: 503, title: "The public demo is disabled."),
          _ => Results.ValidationProblem(new Dictionary<string, string[]> { ["mode"] = ["Choose 200, 400, 500, timeout, or retry-after."] }));
    }).RequireAuthorization().WithName("SetSimulatorMode").Produces(204).Produces(401).Produces(403).ProducesValidationProblem().ProducesProblem(503);
  }

  public static Guid? SessionId(ClaimsPrincipal principal) =>
      Guid.TryParse(principal.FindFirstValue(SessionClaim), out var id) ? id : null;

  private static bool SameOrigin(HttpContext context) =>
      context.Request.Headers["Sec-Fetch-Site"] != "cross-site" &&
      (context.Request.Headers.Origin.Count == 0 ||
       Uri.TryCreate(context.Request.Headers.Origin.ToString(), UriKind.Absolute, out var origin)
       && string.Equals(origin.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase)
       && origin.Scheme == context.Request.Scheme);

  private static async Task<IResult> Start(HttpContext context, DemoSessionHandler handler, bool reset, CancellationToken ct)
  {
    if (!SameOrigin(context) || context.User.HasClaim(claim => claim.Type == ClaimTypes.NameIdentifier)) return Results.Forbid();
    var id = SessionId(context.User);
    if (reset && id is null) return Results.Forbid();
    var result = await handler.Start(id, reset, context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown", ct);
    return await result.Match<Task<IResult>>(async state =>
    {
      if (id != state.SessionId)
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionClaim, state.SessionId.ToString())], CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = true, ExpiresUtc = state.ExpiresAt });
      return Results.Ok(state);
    }, _ => Task.FromResult<IResult>(Results.Problem(statusCode: 503, title: "The public demo is disabled.")),
       _ => Task.FromResult<IResult>(Results.Problem(statusCode: 429, title: "Demo session creation is limited to five per hour per IP address.")));
  }
}
