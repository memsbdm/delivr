using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Delivr.Api.Features.Events;
using Delivr.Application.Features.Demo;
using Delivr.Infrastructure.Persistence;
using Delivr.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Delivr.IntegrationTests.Api;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class RuntimeTests(PostgreSqlFixture postgreSql)
{
  [Fact]
  public async Task WorkerExposesOnlyHealthWhileApiKeepsApplicationRoutes()
  {
    await using var db = CreateContext();
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();

    foreach (var role in new[] { "Worker", "Api" })
    {
      using var process = Start(role);
      using var client = new HttpClient { BaseAddress = new Uri(process.StartInfo.Environment["ASPNETCORE_URLS"]!) };
      try
      {
        await WaitUntilListening(process, client);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(role == "Worker" ? HttpStatusCode.NotFound : HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/me")).StatusCode);
        Assert.Equal(role == "Worker" ? HttpStatusCode.NotFound : HttpStatusCode.Unauthorized,
            (await client.PostAsync("/api/realtime/negotiate?negotiateVersion=1", null)).StatusCode);
      }
      finally
      {
        await Stop(process);
      }
    }
  }

  [Fact]
  public async Task MigrationsAndOwnerProvisioningAreExplicitCommandsWithoutStartingAListener()
  {
    await using var db = CreateContext();
    await db.Database.EnsureDeletedAsync();
    using (var api = Start("Api"))
    using (var client = new HttpClient { BaseAddress = new Uri(api.StartInfo.Environment["ASPNETCORE_URLS"]!) })
    {
      try
      {
        await WaitUntilListening(api, client);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.False(await db.Database.CanConnectAsync());
      }
      finally
      {
        await Stop(api);
      }
    }

    for (var run = 0; run < 2; run++)
    {
      using var migration = Start("Worker", "migrate");
      await WaitForExit(migration);
      Assert.Equal(0, migration.ExitCode);
      Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
      Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    using var provision = Start("Worker", "create-user");
    await provision.StandardInput.WriteLineAsync("Fictional Owner");
    await provision.StandardInput.WriteLineAsync("owner@example.com");
    await provision.StandardInput.WriteLineAsync("fictional-password");
    provision.StandardInput.Close();
    await WaitForExit(provision);
    Assert.Equal(0, provision.ExitCode);
    Assert.Equal(1, await db.Users.CountAsync());
    Assert.Equal(1, await db.Organizations.CountAsync());
  }

  [Fact]
  public async Task OnlyWorkerProcessesDeliveriesAndShutdownLeavesInterruptedAttemptsForLeaseRecovery()
  {
    await using var db = CreateContext();
    await db.Database.EnsureDeletedAsync();
    await db.Database.MigrateAsync();
    using var api = Start(null, enabled: true);
    using var client = new HttpClient { BaseAddress = new Uri(api.StartInfo.Environment["ASPNETCORE_URLS"]!) };
    try
    {
      await WaitUntilListening(api, client);
      var session = (await (await client.PostAsync("/api/demo/session", null)).Content.ReadFromJsonAsync<DemoState>())!;
      var accepted = (await (await client.PostAsJsonAsync(session.IngressPath, new { type = "fictional.payment" }))
          .Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
      await Task.Delay(TimeSpan.FromSeconds(2));
      var pending = (await client.GetFromJsonAsync<GetEventEndpoint.Response>($"/api/events/{accepted.EventId}"))!;
      Assert.Equal("Pending", Assert.Single(pending.Deliveries).Status);
      Assert.Empty(pending.Deliveries[0].Attempts);

      using var worker = Start("Worker", enabled: true);
      try
      {
        var delivered = await WaitForStatus(client, accepted.EventId, "Delivered");
        Assert.Equal(200, Assert.Single(delivered.Deliveries[0].Attempts).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/demo/simulator", new { mode = "timeout" })).StatusCode);
        var interrupted = (await (await client.PostAsJsonAsync(session.IngressPath, new { type = "fictional.interrupted" }))
            .Content.ReadFromJsonAsync<IngestEventEndpoint.Response>())!;
        await WaitForStatus(client, interrupted.EventId, "Processing");
        await Stop(worker);
        var detail = (await client.GetFromJsonAsync<GetEventEndpoint.Response>($"/api/events/{interrupted.EventId}"))!;
        Assert.Equal("Processing", Assert.Single(detail.Deliveries).Status);
        Assert.Null(Assert.Single(detail.Deliveries[0].Attempts).FinishedAt);
      }
      finally { await Stop(worker); }
    }
    finally { await Stop(api); }
  }

  [Fact]
  public async Task UnknownRoleFailsInsteadOfSilentlyStartingAnApi()
  {
    using var process = Start("Wroker");
    await WaitForExit(process);
    Assert.Equal(1, process.ExitCode);
  }

  private AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
      .UseNpgsql(postgreSql.ConnectionString).Options);

  private Process Start(string? role, string? command = null, bool enabled = false)
  {
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    var start = new ProcessStartInfo("dotnet")
    {
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      RedirectStandardInput = true,
      UseShellExecute = false
    };
    start.ArgumentList.Add(typeof(Program).Assembly.Location);
    if (command is not null) start.ArgumentList.Add(command);
    start.Environment["ConnectionStrings__Delivr"] = postgreSql.ConnectionString;
    start.Environment.Remove("Runtime__Role");
    if (role is not null) start.Environment["Runtime__Role"] = role;
    start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
    start.Environment["DOTNET_ENVIRONMENT"] = "Development";
    start.Environment["Delivery__Enabled"] = enabled.ToString();
    start.Environment["Demo__Enabled"] = enabled.ToString();
    if (enabled)
    {
      start.Environment["SecretEncryption__ActiveKeyVersion"] = "runtime-test";
      start.Environment["SecretEncryption__Keys__runtime-test"] = Convert.ToBase64String(new byte[32]);
    }
    start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
    listener.Stop();
    var process = Process.Start(start)!;
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    return process;
  }

  private static async Task<GetEventEndpoint.Response> WaitForStatus(HttpClient client, Guid eventId, string status)
  {
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    while (true)
    {
      var detail = (await client.GetFromJsonAsync<GetEventEndpoint.Response>($"/api/events/{eventId}", timeout.Token))!;
      if (Assert.Single(detail.Deliveries).Status == status) return detail;
      await Task.Delay(50, timeout.Token);
    }
  }

  private static async Task WaitForExit(Process process)
  {
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    try { await process.WaitForExitAsync(timeout.Token); }
    finally
    {
      if (!process.HasExited)
      {
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
      }
    }
  }

  private static async Task Stop(Process process)
  {
    if (process.HasExited) return;
    if (OperatingSystem.IsWindows()) process.Kill(entireProcessTree: true);
    else
    {
      using var signal = Process.Start("kill", $"-TERM {process.Id}")!;
      await signal.WaitForExitAsync();
    }
    await WaitForExit(process);
    if (!OperatingSystem.IsWindows()) Assert.Equal(0, process.ExitCode);
  }

  private static async Task WaitUntilListening(Process process, HttpClient client)
  {
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    while (!process.HasExited)
    {
      try
      {
        await client.GetAsync("/health/live", timeout.Token);
        return;
      }
      catch (HttpRequestException) { await Task.Delay(50, timeout.Token); }
    }
    Assert.Fail($"Backend exited before listening (exit code {process.ExitCode}).");
  }
}
