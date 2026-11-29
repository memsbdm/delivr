using Delivr.Application.Features.Auth;
using Delivr.Application.Features.Projects;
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

    return services;
  }
}
