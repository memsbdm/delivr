using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Persistence.Interceptors;
using Delivr.Infrastructure.Persistence.Repositories;
using Delivr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Delivr.Infrastructure;

public static class DependencyInjection
{
  public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
  {
    var connectionString = configuration.GetConnectionString("Delivr")
        ?? throw new InvalidOperationException("Connection string 'Delivr' is required.");

    services.AddSingleton(TimeProvider.System);
    services.AddSingleton<TimestampInterceptor>();
    services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        options
            .UseNpgsql(connectionString)
            .AddInterceptors(serviceProvider.GetRequiredService<TimestampInterceptor>()));
    services.AddScoped<IUserRepository, UserRepository>();
    services.AddScoped<IProjectRepository, ProjectRepository>();
    services.AddScoped<ISourceRepository, SourceRepository>();
    services.AddScoped<IDestinationRepository, DestinationRepository>();
    services.AddScoped<IRouteRepository, RouteRepository>();
    services.AddScoped<IEventRepository, EventRepository>();
    services.AddScoped<IPasswordHasher, PasswordHasher>();
    services.AddSingleton<ISigningSecretGenerator, SigningSecretGenerator>();
    services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
    services.Configure<SecretEncryptionOptions>(configuration.GetSection(SecretEncryptionOptions.SectionName));

    return services;
  }
}
