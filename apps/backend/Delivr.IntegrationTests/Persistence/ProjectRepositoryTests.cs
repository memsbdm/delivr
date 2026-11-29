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
public sealed class ProjectRepositoryTests(PostgreSqlFixture postgreSql)
{
  private static readonly DateTimeOffset InitialTime = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public async Task QueriesAreScopedToTheOrganization()
  {
    await using var database = await CreateDatabaseAsync();
    var firstOrganization = await database.AddOrganization();
    var secondOrganization = await database.AddOrganization();
    var firstProject = new Project(firstOrganization.Id, CreateName("First"));
    var secondProject = new Project(secondOrganization.Id, CreateName("Second"));
    Assert.True(await database.Repository.TryCreate(firstProject, CancellationToken.None));
    Assert.True(await database.Repository.TryCreate(secondProject, CancellationToken.None));

    var firstProjects = await database.Repository.List(
        firstOrganization.Id,
        includeArchived: true,
        CancellationToken.None);
    var inaccessibleProject = await database.Repository.GetById(
        firstOrganization.Id,
        secondProject.Id,
        CancellationToken.None);

    Assert.Collection(firstProjects, project => Assert.Equal(firstProject.Id, project.Id));
    Assert.Null(inaccessibleProject);
  }

  [Fact]
  public async Task ArchivedProjectsAreHiddenByDefaultAndTheirNamesCanBeReused()
  {
    await using var database = await CreateDatabaseAsync();
    var organization = await database.AddOrganization();
    var archivedProject = new Project(organization.Id, CreateName("Payments"));
    Assert.True(await database.Repository.TryCreate(archivedProject, CancellationToken.None));

    archivedProject.Archive(InitialTime.AddHours(1));
    await database.Repository.Update(archivedProject, CancellationToken.None);
    var replacement = new Project(organization.Id, CreateName("PAYMENTS"));
    var replacementCreated = await database.Repository.TryCreate(replacement, CancellationToken.None);

    var active = await database.Repository.List(organization.Id, false, CancellationToken.None);
    var all = await database.Repository.List(organization.Id, true, CancellationToken.None);

    Assert.True(replacementCreated);
    Assert.Collection(active, project => Assert.Equal(replacement.Id, project.Id));
    Assert.Equal(2, all.Count);
    Assert.Contains(all, project => project.Id == archivedProject.Id && project.IsArchived);
  }

  [Fact]
  public async Task ActiveNamesAreUniqueWithinAnOrganizationIgnoringCase()
  {
    await using var database = await CreateDatabaseAsync();
    var organization = await database.AddOrganization();
    Assert.True(await database.Repository.TryCreate(
        new Project(organization.Id, CreateName("Payments")),
        CancellationToken.None));

    var duplicateCreated = await database.Repository.TryCreate(
        new Project(organization.Id, CreateName("payments")),
        CancellationToken.None);

    Assert.False(duplicateCreated);
  }

  private async Task<TestDatabase> CreateDatabaseAsync()
  {
    var timeProvider = new FakeTimeProvider(InitialTime);
    var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(postgreSql.ConnectionString)
        .AddInterceptors(new TimestampInterceptor(timeProvider))
        .Options;
    var context = new AppDbContext(options);
    await context.Database.EnsureDeletedAsync();
    await context.Database.MigrateAsync();
    return new TestDatabase(context, new ProjectRepository(context));
  }

  private static ProjectName CreateName(string value) =>
      Assert.IsType<ProjectName>(ProjectName.Create(value).Value);

  private sealed record TestDatabase(AppDbContext Context, ProjectRepository Repository) : IAsyncDisposable
  {
    public async Task<Organization> AddOrganization()
    {
      var organization = new Organization();
      await Context.Organizations.AddAsync(organization);
      await Context.SaveChangesAsync();
      return organization;
    }

    public ValueTask DisposeAsync() => Context.DisposeAsync();
  }
}
