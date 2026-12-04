using System.Reflection;
using Delivr.Api.Authorization;
using Delivr.Api.Cli;
using Delivr.Api.Features.Auth;
using Delivr.Api.Features.Demo;
using Delivr.Api.Features.Destinations;
using Delivr.Api.Features.Events;
using Delivr.Api.Features.Projects;
using Delivr.Api.Features.Realtime;
using Delivr.Api.Features.Routes;
using Delivr.Api.Features.Sources;
using Delivr.Api.Health;
using Delivr.Api.Observability;
using Delivr.Application;
using Delivr.Application.Abstractions.Authorization;
using Delivr.Application.Abstractions.Realtime;
using Delivr.Application.Features.Events;
using Delivr.Infrastructure;
using Delivr.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.OpenApi;

var isCreateUserCommand = CreateUserCli.IsRequested(args);
var isOpenApiGeneration = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
var builder = WebApplication.CreateBuilder(isCreateUserCommand ? [] : args);

builder.AddObservability();
builder.Services.AddApplication();
builder.Services.Configure<Delivr.Application.Features.Demo.DemoOptions>(builder.Configuration.GetSection("Demo"));
builder.Services.AddSingleton(builder.Configuration.GetSection("Ingress").Get<IngressLimits>() ?? new IngressLimits());
builder.Services.AddOpenApi(options =>
{
  options.CreateSchemaReferenceId = jsonTypeInfo => jsonTypeInfo.Type.DeclaringType is { } declaringType
      ? $"{declaringType.Name}{jsonTypeInfo.Type.Name}"
      : OpenApiOptions.CreateDefaultSchemaReferenceId(jsonTypeInfo);
});
builder.Services.AddProblemDetails();
builder.Services.AddSignalR();

if (!isOpenApiGeneration)
{
  builder.Services.AddInfrastructure(builder.Configuration);
  builder.Services.AddApiHealthChecks();
  if (!isCreateUserCommand)
  {
    builder.Services.AddSingleton<IHistoryNotifications, SignalRHistoryNotifications>();
    builder.Services.AddHistoryNotifications();
  }
}

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("Delivr");

if (!isOpenApiGeneration)
{
  dataProtection.PersistKeysToDbContext<AppDbContext>();
}

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
      options.Cookie.HttpOnly = true;
      options.Cookie.Name = "delivr.session";
      options.Cookie.SameSite = SameSiteMode.Lax;
      options.ExpireTimeSpan = TimeSpan.FromDays(7);
      options.SlidingExpiration = false;
      options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
          ? CookieSecurePolicy.SameAsRequest
          : CookieSecurePolicy.Always;
      options.Events.OnRedirectToLogin = context =>
      {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
      };
      options.Events.OnRedirectToAccessDenied = context =>
      {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
      };
    });

builder.Services.AddAuthorization(options => options.AddPolicy("Private", policy =>
    policy.RequireAuthenticatedUser().RequireClaim(System.Security.Claims.ClaimTypes.NameIdentifier)));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentOrganization>();
builder.Services.AddScoped<ICurrentOrganization>(provider => provider.GetRequiredService<CurrentOrganization>());

var app = builder.Build();

if (isCreateUserCommand)
{
  Environment.ExitCode = await CreateUserCli.Run(app.Services, CancellationToken.None);
  return;
}

app.UsePrivacySafeTelemetry();
app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapAuthEndpoints();
api.MapDemoEndpoints();
api.MapDestinationEndpoints();
api.MapProjectEndpoints();
api.MapRouteEndpoints();
api.MapSourceEndpoints();
api.MapEventEndpoints();
app.MapHub<HistoryHub>("/api/realtime", options => options.CloseOnAuthenticationExpiration = true)
    .RequireAuthorization();
app.MapIngestEventEndpoint();

if (!isOpenApiGeneration)
{
  app.MapApiHealthChecks();
}

app.Run();

public partial class Program;
