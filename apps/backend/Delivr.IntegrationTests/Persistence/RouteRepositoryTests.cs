using Delivr.Application.Abstractions.Persistence;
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
public sealed class RouteRepositoryTests(PostgreSqlFixture postgreSql)
{
  [Fact]
  public async Task RoutesAreUniqueProjectScopedAndRemovable()
  {
    await using var database = await CreateDatabase();
    var first = await database.AddProject("First");
    var second = await database.AddProject("Second");
    var source = await database.AddSource(first, "Orders");
    var destination = await database.AddDestination(first, "Warehouse");
    var route = new Route(first.Id, source.Id, destination.Id);

    var added = await database.Routes.Add(route, CancellationToken.None);
    var duplicate = await database.Routes.Add(new Route(first.Id, source.Id, destination.Id), CancellationToken.None);
    var visible = await database.Routes.List(first.OrganizationId, first.Id, CancellationToken.None);
    var inaccessible = await database.Routes.List(second.OrganizationId, first.Id, CancellationToken.None);
    var removedByOtherOrganization = await database.Routes.Remove(second.OrganizationId, first.Id, route.Id, CancellationToken.None);
    var removed = await database.Routes.Remove(first.OrganizationId, first.Id, route.Id, CancellationToken.None);

    Assert.Equal(AddRouteResult.Added, added);
    Assert.Equal(AddRouteResult.Duplicate, duplicate);
    Assert.Single(visible);
    Assert.Empty(inaccessible);
    Assert.False(removedByOtherOrganization);
    Assert.True(removed);
    Assert.Empty(await database.Routes.List(first.OrganizationId, first.Id, CancellationToken.None));
  }

  [Fact]
  public async Task DatabaseRejectsCrossProjectRoute()
  {
    await using var database = await CreateDatabase();
    var first = await database.AddProject("First");
    var second = await database.AddProject("Second");
    var source = await database.AddSource(first, "Orders");
    var destination = await database.AddDestination(second, "Warehouse");

    await Assert.ThrowsAsync<DbUpdateException>(() =>
        database.Routes.Add(new Route(first.Id, source.Id, destination.Id), CancellationToken.None));
  }

  private async Task<TestDatabase> CreateDatabase()
  {
    var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(postgreSql.ConnectionString)
        .AddInterceptors(new TimestampInterceptor(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero))))
        .Options;
    var context = new AppDbContext(options);
    await context.Database.EnsureDeletedAsync();
    await context.Database.MigrateAsync();
    return new(context, new RouteRepository(context), new ProjectRepository(context),
        new SourceRepository(context), new DestinationRepository(context));
  }

  private sealed record TestDatabase(AppDbContext Context, RouteRepository Routes,
      ProjectRepository Projects, SourceRepository Sources, DestinationRepository Destinations) : IAsyncDisposable
  {
    public async Task<Project> AddProject(string name)
    {
      var organization = new Organization();
      var project = new Project(organization.Id, Assert.IsType<ProjectName>(ProjectName.Create(name).Value));
      Context.Add(organization);
      await Context.SaveChangesAsync();
      Assert.True(await Projects.TryCreate(project, CancellationToken.None));
      return project;
    }

    public async Task<Source> AddSource(Project project, string name)
    {
      var source = new Source(project.Id, Assert.IsType<SourceName>(SourceName.Create(name).Value), RoutingKey.Generate());
      await Sources.Add(source, CancellationToken.None);
      return source;
    }

    public async Task<Destination> AddDestination(Project project, string name)
    {
      var destination = new Destination(project.Id, Assert.IsType<DestinationName>(DestinationName.Create(name).Value),
          Assert.IsType<DestinationUrl>(DestinationUrl.Create("https://example.com/hooks").Value), [1], "v1");
      await Destinations.Add(destination, CancellationToken.None);
      return destination;
    }

    public ValueTask DisposeAsync() => Context.DisposeAsync();
  }
}
