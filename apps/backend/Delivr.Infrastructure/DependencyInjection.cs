using Delivr.Application.Abstractions.Outbound;
using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Infrastructure.Outbound;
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
  public static IServiceCollection AddHistoryNotifications(this IServiceCollection services) =>
      services.AddHostedService<HistoryNotificationListener>();

  public static IServiceCollection AddWorkers(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddHostedService<RetentionCleanupWorker>();
    if (configuration.GetValue<bool>("Delivery:Enabled")) services.AddHostedService<DeliveryWorker>();
    return services;
  }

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
    services.AddScoped<IDemoRepository, DemoRepository>();
    services.AddScoped<IProjectRepository, ProjectRepository>();
    services.AddScoped<ISourceRepository, SourceRepository>();
    services.AddScoped<IDestinationRepository, DestinationRepository>();
    services.AddScoped<IRouteRepository, RouteRepository>();
    services.AddScoped<IEventRepository, EventRepository>();
    services.AddScoped<IDeliveryRepository, DeliveryRepository>();
    services.AddOptions<DeliveryOptions>().Bind(configuration.GetSection("Delivery"))
        .Validate(options => options.Timeout > TimeSpan.Zero && options.Timeout <= TimeSpan.FromMinutes(5),
            "Delivery timeout must be greater than zero and at most five minutes.")
        .Validate(options => options.LeaseDuration > options.Timeout,
            "Delivery lease duration must exceed the HTTP timeout.")
        .Validate(options => options.MaxConcurrency > 0 && options.MaxConcurrencyPerDestination > 0,
            "Delivery concurrency limits must be positive.").ValidateOnStart();
    services.AddSingleton<PublicHttpsConnector>();
    services.AddHttpClient<IOutboundDelivery, HttpOutboundDelivery>(client => client.Timeout = Timeout.InfiniteTimeSpan)
        .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
        {
          AllowAutoRedirect = false,
          UseCookies = false,
          UseProxy = false,
          PooledConnectionLifetime = TimeSpan.Zero,
          ConnectCallback = provider.GetRequiredService<PublicHttpsConnector>().Connect,
          MaxResponseHeadersLength = 16
        })
        .RemoveAllLoggers();
    services.AddScoped<IPasswordHasher, PasswordHasher>();
    services.AddSingleton<ISigningSecretGenerator, SigningSecretGenerator>();
    services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
    // Disabled demos and session authorization must not require loading encryption keys.
    services.AddScoped<Func<ISecretProtector>>(provider => () => provider.GetRequiredService<ISecretProtector>());
    services.Configure<SecretEncryptionOptions>(configuration.GetSection(SecretEncryptionOptions.SectionName));

    return services;
  }
}
