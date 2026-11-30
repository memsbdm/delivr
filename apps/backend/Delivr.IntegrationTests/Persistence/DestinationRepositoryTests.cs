using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Persistence.Interceptors;
using Delivr.Infrastructure.Persistence.Repositories;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Delivr.IntegrationTests.Persistence;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class DestinationRepositoryTests(PostgreSqlFixture postgreSql)
{
  private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public async Task QueriesCannotCrossOrganizationBoundariesAndPersistKeyVersion()
  {
    await using var database = await CreateDatabase();
    var firstProject = await database.AddProject("First");
    var secondProject = await database.AddProject("Second");
    var destination = new Destination(
        secondProject.Id,
        Name("Production"),
        Url("https://hooks.example.com/events"),
        [1, 2, 3],
        "v7");
    await database.Repository.Add(destination, CancellationToken.None);

    var inaccessible = await database.Repository.GetById(
        firstProject.OrganizationId, secondProject.Id, destination.Id, CancellationToken.None);
    var wrongOrganization = await database.Repository.List(
        firstProject.OrganizationId, secondProject.Id, true, CancellationToken.None);
    var persisted = await database.Repository.GetById(
        secondProject.OrganizationId, secondProject.Id, destination.Id, CancellationToken.None);

    Assert.Null(inaccessible);
    Assert.Empty(wrongOrganization);
    Assert.NotNull(persisted);
    Assert.Equal("v7", persisted.EncryptionKeyVersion);
    Assert.Equal([1, 2, 3], persisted.EncryptedSigningSecret);
  }

  private async Task<TestDatabase> CreateDatabase()
  {
    var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(postgreSql.ConnectionString)
        .AddInterceptors(new TimestampInterceptor(new FakeTimeProvider(Now)))
        .Options;
    var context = new AppDbContext(options);
    await context.Database.EnsureDeletedAsync();
    await context.Database.MigrateAsync();
    return new(context, new DestinationRepository(context), new ProjectRepository(context));
  }

  private static DestinationName Name(string value) =>
      Assert.IsType<DestinationName>(DestinationName.Create(value).Value);

  private static DestinationUrl Url(string value) =>
      Assert.IsType<DestinationUrl>(DestinationUrl.Create(value).Value);

  private sealed record TestDatabase(
      AppDbContext Context,
      DestinationRepository Repository,
      ProjectRepository ProjectRepository) : IAsyncDisposable
  {
    public async Task<Project> AddProject(string name)
    {
      var organization = new Organization();
      var project = new Project(organization.Id, Assert.IsType<ProjectName>(ProjectName.Create(name).Value));
      Context.Add(organization);
      await Context.SaveChangesAsync();
      Assert.True(await ProjectRepository.TryCreate(project, CancellationToken.None));
      return project;
    }

    public ValueTask DisposeAsync() => Context.DisposeAsync();
  }
}
