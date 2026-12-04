using Delivr.Application.Features.Auth;
using Delivr.Application.Features.Deliveries;
using Delivr.Application.Features.Destinations;
using Delivr.Application.Features.Events;
using Delivr.Application.Features.Projects;
using Delivr.Application.Features.Routes;
using Delivr.Application.Features.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace Delivr.Application;

public static class DependencyInjection
{
  public static IServiceCollection AddApplication(this IServiceCollection services)
  {
    services.AddScoped<LoginHandler>();
    services.AddScoped<CreateUserHandler>();
    services.AddScoped<ListProjectsHandler>();
    services.AddScoped<GetProjectHandler>();
    services.AddScoped<CreateProjectHandler>();
    services.AddScoped<RenameProjectHandler>();
    services.AddScoped<ArchiveProjectHandler>();
    services.AddScoped<ListSourcesHandler>();
    services.AddScoped<CreateSourceHandler>();
    services.AddScoped<SetSourceEnabledHandler>();
    services.AddScoped<ArchiveSourceHandler>();
    services.AddScoped<RotateSourceRoutingKeyHandler>();
    services.AddScoped<ListDestinationsHandler>();
    services.AddScoped<GetDestinationHandler>();
    services.AddScoped<CreateDestinationHandler>();
    services.AddScoped<UpdateDestinationHandler>();
    services.AddScoped<SetDestinationEnabledHandler>();
    services.AddScoped<ArchiveDestinationHandler>();
    services.AddScoped<RotateDestinationSigningSecretHandler>();
    services.AddScoped<ListRoutesHandler>();
    services.AddScoped<CreateRouteHandler>();
    services.AddScoped<RemoveRouteHandler>();
    services.AddScoped<IngestEventHandler>();
    services.AddScoped<ListEventsHandler>();
    services.AddScoped<GetEventHandler>();
    services.AddScoped<GetEventStatisticsHandler>();
    services.AddScoped<ReplayDeliveryHandler>();
    services.AddScoped<ProcessDeliveryHandler>();
    services.AddScoped<Features.Demo.DemoSessionHandler>();

    return services;
  }
}
