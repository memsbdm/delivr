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
public sealed class UserRepositoryTests(PostgreSqlFixture postgreSql)
{
  private static readonly DateTimeOffset InitialTime = new(
      2026,
      11,
      27,
      12,
      0,
      0,
      TimeSpan.Zero);

  [Fact]
  public async Task TryCreatePersistsAnOrganizationAndUserAtomically()
  {
    await using var database = await CreateDatabaseAsync();
    var (organization, user) = CreateUser("User@Example.com");

    var created = await database.Repository.TryCreate(organization, user, CancellationToken.None);
    database.Context.ChangeTracker.Clear();

    var byEmail = await database.Repository.GetUserByEmail(
        CreateEmail("user@example.com"),
        CancellationToken.None);
    var byId = await database.Repository.GetUserById(user.Id, CancellationToken.None);

    Assert.True(created);
    Assert.NotNull(byEmail);
    Assert.Equal(user.Id, byEmail.Id);
    Assert.Equal("user@example.com", byEmail.Email.Value);
    Assert.Equal("Mehmet Badem", byEmail.FullName.Value);
    Assert.Equal(organization.Id, byEmail.OrganizationId);
    Assert.Equal("stored-hash", byEmail.PasswordHash);
    Assert.NotNull(byId);
    Assert.Equal(user.Id, byId.Id);
  }

  [Fact]
  public async Task TryCreateReturnsFalseForADuplicateEmailWithoutLeavingAnOrganization()
  {
    await using var database = await CreateDatabaseAsync();
    var (firstOrganization, firstUser) = CreateUser("user@example.com");
    await database.Repository.TryCreate(firstOrganization, firstUser, CancellationToken.None);

    var (duplicateOrganization, duplicateUser) = CreateUser("USER@example.com");
    var duplicateCreated = await database.Repository.TryCreate(
        duplicateOrganization,
        duplicateUser,
        CancellationToken.None);

    Assert.False(duplicateCreated);
    Assert.Equal(1, await database.Context.Users.CountAsync());
    Assert.Equal(1, await database.Context.Organizations.CountAsync());
  }

  [Fact]
  public async Task TimestampInterceptorSetsCreationAndUpdateTimes()
  {
    await using var database = await CreateDatabaseAsync();
    var (organization, user) = CreateUser("user@example.com");
    await database.Repository.TryCreate(organization, user, CancellationToken.None);

    Assert.Equal(InitialTime, user.CreatedAt);
    Assert.Equal(InitialTime, user.UpdatedAt);

    database.TimeProvider.Advance(TimeSpan.FromHours(2));
    user.PasswordHash = "updated-hash";
    await database.Context.SaveChangesAsync();

    Assert.Equal(InitialTime, user.CreatedAt);
    Assert.Equal(InitialTime.AddHours(2), user.UpdatedAt);
  }

  private async Task<TestDatabase> CreateDatabaseAsync()
  {
    var timeProvider = new FakeTimeProvider(InitialTime);
    var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(postgreSql.ConnectionString)
        .AddInterceptors(new TimestampInterceptor(timeProvider))
        .Options;
    var dbContext = new AppDbContext(options);

    await dbContext.Database.EnsureDeletedAsync();
    await dbContext.Database.MigrateAsync();

    return new TestDatabase(
        dbContext,
        new UserRepository(dbContext),
        timeProvider);
  }

  private static (Organization Organization, User User) CreateUser(string email)
  {
    var organization = new Organization();
    var fullName = Assert.IsType<FullName>(FullName.Create("Mehmet Badem").Value);
    var user = new User(organization.Id, fullName, CreateEmail(email), "stored-hash");
    return (organization, user);
  }

  private static Email CreateEmail(string value)
  {
    return Assert.IsType<Email>(Email.Create(value).Value);
  }

  private sealed record TestDatabase(
      AppDbContext Context,
      UserRepository Repository,
      FakeTimeProvider TimeProvider) : IAsyncDisposable
  {
    public ValueTask DisposeAsync()
    {
      return Context.DisposeAsync();
    }
  }
}
