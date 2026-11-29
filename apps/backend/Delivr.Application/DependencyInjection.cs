using Delivr.Application.Features.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Delivr.Application;

public static class DependencyInjection
{
  public static IServiceCollection AddApplication(this IServiceCollection services)
  {
    services.AddScoped<LoginHandler>();
    services.AddScoped<CreateUserHandler>();

    return services;
  }
}
