using System.Net;
using System.Net.Http.Json;
using Delivr.Api.Features.Auth;
using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Delivr.Infrastructure.Persistence;
using Delivr.Infrastructure.Security;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Delivr.IntegrationTests.Api;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class AuthApiTests(PostgreSqlFixture postgreSql)
{
  [Fact]
  public async Task UnauthenticatedManagementAccessReturnsUnauthorized()
  {
    await using var factory = await CreateFactory();
    using var client = factory.CreateClient();

    var response = await client.GetAsync("/api/me");
    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    Assert.Empty(await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task LoginCreatesASevenDayPersistentCookieAndMeReturnsTheIdentity()
  {
    await using var factory = await CreateFactory();
    await SeedUser(factory, "mbadem@example.com");
    using var client = factory.CreateClient();
    var beforeLogin = DateTimeOffset.UtcNow;

    var login = await client.PostAsJsonAsync("/api/login", new { email = "MBADEM@example.com", password = "secret123" });
    var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), value => value.StartsWith("delivr.session=", StringComparison.Ordinal));
    var expiresPart = Assert.Single(cookie.Split(';'), part => part.TrimStart().StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
    var expiresAt = DateTimeOffset.Parse(expiresPart.Split('=', 2)[1], System.Globalization.CultureInfo.InvariantCulture);

    Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
    Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    Assert.InRange(expiresAt, beforeLogin.AddDays(7).AddMinutes(-1), beforeLogin.AddDays(7).AddMinutes(1));

    await using (var scope = factory.Services.CreateAsyncScope())
    {
      var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
      Assert.Single(await context.DataProtectionKeys.ToListAsync());
    }

    var me = await client.GetFromJsonAsync<GetMeEndpoint.Response>("/api/me");
    Assert.NotNull(me);
    Assert.Equal("Mehmet Badem", me.FullName);
    Assert.Equal("mbadem@example.com", me.Email);
  }

  [Fact]
  public async Task LoginWithInvalidEmailReturnsAFieldValidationProblem()
  {
    await using var factory = await CreateFactory();
    using var client = factory.CreateClient();

    var response = await client.PostAsJsonAsync("/api/login", new { email = "invalid", password = "secret123" });
    var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    Assert.NotNull(problem);
    Assert.Equal(["Email must contain '@' symbol."], problem.Errors["email"]);
  }

  [Fact]
  public async Task LogoutInvalidatesTheSession()
  {
    await using var factory = await CreateFactory();
    await SeedUser(factory, "mbadem@example.com");
    using var client = factory.CreateClient();
    await client.PostAsJsonAsync("/api/login", new { email = "mbadem@example.com", password = "secret123" });

    var logout = await client.PostAsJsonAsync("/api/logout", new { });
    var me = await client.GetAsync("/api/me");

    Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
  }

  private async Task<AuthWebApplicationFactory> CreateFactory()
  {
    var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(postgreSql.ConnectionString)
        .Options;
    await using var context = new AppDbContext(options);
    await context.Database.EnsureDeletedAsync();
    await context.Database.MigrateAsync();
    return new AuthWebApplicationFactory(postgreSql.ConnectionString);
  }

  private static async Task SeedUser(AuthWebApplicationFactory factory, string emailValue)
  {
    await using var scope = factory.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = new PasswordHasher();
    var organization = new Organization();
    var fullName = Assert.IsType<FullName>(FullName.Create("Mehmet Badem").Value);
    var email = Assert.IsType<Email>(Email.Create(emailValue).Value);
    context.Organizations.Add(organization);
    context.Users.Add(new User(organization.Id, fullName, email, hasher.Hash("secret123")));
    await context.SaveChangesAsync();
  }

  private sealed class AuthWebApplicationFactory(string connectionString) : WebApplicationFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      builder.UseEnvironment("Development");
      builder.UseSetting("ConnectionStrings:Delivr", connectionString);
      builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
          new Dictionary<string, string?>
          {
            ["ConnectionStrings:Delivr"] = connectionString,
          }));
    }
  }
}
