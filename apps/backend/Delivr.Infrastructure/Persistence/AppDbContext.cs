using Delivr.Domain.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Delivr.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
  public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
  public DbSet<DemoSession> DemoSessions => Set<DemoSession>();
  public DbSet<Destination> Destinations => Set<Destination>();
  public DbSet<Event> Events => Set<Event>();
  public DbSet<Delivery> Deliveries => Set<Delivery>();
  public DbSet<Attempt> Attempts => Set<Attempt>();
  public DbSet<Organization> Organizations => Set<Organization>();
  public DbSet<Project> Projects => Set<Project>();
  public DbSet<Route> Routes => Set<Route>();
  public DbSet<Source> Sources => Set<Source>();
  public DbSet<User> Users => Set<User>();
  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
  }
}
