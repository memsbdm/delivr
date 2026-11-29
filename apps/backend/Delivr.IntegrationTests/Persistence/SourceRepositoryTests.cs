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
public sealed class SourceRepositoryTests(PostgreSqlFixture postgreSql)
{
  private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public async Task ManagementQueriesCannotCrossOrganizationBoundaries()
  {
    await using var database = await CreateDatabase();
    var firstProject = await database.AddProject("First");
    var secondProject = await database.AddProject("Second");
    var source = new Source(secondProject.Id, SourceName("GitHub"), RoutingKey.Generate());
    await database.Repository.Add(source, CancellationToken.None);

    var inaccessible = await database.Repository.GetById(
        firstProject.OrganizationId, secondProject.Id, source.Id, CancellationToken.None);
    var wrongProject = await database.Repository.List(
        firstProject.OrganizationId, secondProject.Id, true, CancellationToken.None);

    Assert.Null(inaccessible);
    Assert.Empty(wrongProject);
  }

  [Fact]
  public async Task IngressLookupTreatsExpiredDisabledArchivedProjectAndUnknownKeysAsMissing()
  {
    await using var database = await CreateDatabase();
    var project = await database.AddProject("Ingress");
    var active = new Source(project.Id, SourceName("Active"), RoutingKey.Generate());
    var expiredKey = active.RoutingKey;
    active.Rotate(RoutingKey.Generate(), Now.AddHours(1));
    var disabled = new Source(project.Id, SourceName("Disabled"), RoutingKey.Generate());
    disabled.SetEnabled(false);
    var archived = new Source(project.Id, SourceName("Archived"), RoutingKey.Generate());
    archived.Archive(Now);
    await database.Repository.Add(active, CancellationToken.None);
    await database.Repository.Add(disabled, CancellationToken.None);
    await database.Repository.Add(archived, CancellationToken.None);

    Assert.NotNull(await database.Repository.GetAcceptingByRoutingKey(active.RoutingKey, Now, CancellationToken.None));
    Assert.NotNull(await database.Repository.GetAcceptingByRoutingKey(expiredKey, Now.AddMinutes(30), CancellationToken.None));
    Assert.Null(await database.Repository.GetAcceptingByRoutingKey(expiredKey, Now.AddHours(1), CancellationToken.None));
    Assert.Null(await database.Repository.GetAcceptingByRoutingKey(disabled.RoutingKey, Now, CancellationToken.None));
    Assert.Null(await database.Repository.GetAcceptingByRoutingKey(archived.RoutingKey, Now, CancellationToken.None));
    Assert.Null(await database.Repository.GetAcceptingByRoutingKey(RoutingKey.Generate(), Now, CancellationToken.None));

    project.Archive(Now);
    await database.ProjectRepository.Update(project, CancellationToken.None);

    Assert.Null(await database.Repository.GetAcceptingByRoutingKey(active.RoutingKey, Now, CancellationToken.None));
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
    return new(context, new SourceRepository(context), new ProjectRepository(context));
  }

  private static SourceName SourceName(string value) =>
      Assert.IsType<SourceName>(Delivr.Domain.ValueObjects.SourceName.Create(value).Value);

  private sealed record TestDatabase(
      AppDbContext Context,
      SourceRepository Repository,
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
