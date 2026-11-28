using Testcontainers.PostgreSql;

namespace Delivr.IntegrationTests.Infrastructure;

public sealed class PostgreSqlFixture : IAsyncLifetime
{
  private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
      .WithDatabase("delivr_tests")
      .WithUsername("delivr")
      .WithPassword("delivr-tests-password")
      .Build();

  public string ConnectionString => _container.GetConnectionString();

  public Task InitializeAsync()
  {
    return _container.StartAsync();
  }

  public Task DisposeAsync()
  {
    return _container.DisposeAsync().AsTask();
  }
}
