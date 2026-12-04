using Delivr.Application.Abstractions.Persistence;
using Delivr.Application.Abstractions.Security;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Delivr.Infrastructure.Persistence.Repositories;

public sealed class DestinationRepository(AppDbContext dbContext) : IDestinationRepository
{
  public async Task<IReadOnlyList<Destination>> List(
      Guid organizationId, Guid projectId, bool includeArchived, CancellationToken cancellationToken) =>
      await dbContext.Destinations
          .Where(destination => destination.ProjectId == projectId
              && destination.Project.OrganizationId == organizationId
              && (includeArchived || destination.ArchivedAt == null))
          .OrderBy(destination => destination.CreatedAt)
          .ToListAsync(cancellationToken);

  public Task<Destination?> GetById(
      Guid organizationId, Guid projectId, Guid destinationId, CancellationToken cancellationToken) =>
      dbContext.Destinations.FirstOrDefaultAsync(
          destination => destination.Id == destinationId
              && destination.ProjectId == projectId
              && destination.Project.OrganizationId == organizationId,
          cancellationToken);

  public Task<bool> ProjectIsActive(Guid organizationId, Guid projectId, CancellationToken cancellationToken) =>
      dbContext.Projects.AnyAsync(
          project => project.Id == projectId
              && project.OrganizationId == organizationId
              && project.ArchivedAt == null,
          cancellationToken);

  public async Task Add(Destination destination, CancellationToken cancellationToken)
  {
    await dbContext.Destinations.AddAsync(destination, cancellationToken);
    await dbContext.SaveChangesAsync(cancellationToken);
  }

  public Task Update(Destination destination, CancellationToken cancellationToken) =>
      dbContext.SaveChangesAsync(cancellationToken);

  public Task<Destination?> SetEnabled(Guid organizationId, Guid projectId, Guid destinationId,
      bool enabled, CancellationToken cancellationToken) =>
      ChangeLifecycle(organizationId, projectId, destinationId, enabled, null, cancellationToken);

  public Task<Destination?> Archive(Guid organizationId, Guid projectId, Guid destinationId,
      DateTimeOffset archivedAt, CancellationToken cancellationToken) =>
      ChangeLifecycle(organizationId, projectId, destinationId, false, archivedAt, cancellationToken);

  private async Task<Destination?> ChangeLifecycle(Guid organizationId, Guid projectId, Guid destinationId,
      bool enabled, DateTimeOffset? archivedAt, CancellationToken cancellationToken)
  {
    await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
    var selected = await dbContext.Destinations.FromSqlInterpolated($"""
        SELECT d.* FROM "Destinations" d JOIN "Projects" p ON p."Id" = d."ProjectId"
        WHERE d."Id" = {destinationId} AND d."ProjectId" = {projectId}
          AND p."OrganizationId" = {organizationId}
        FOR UPDATE OF d
        """).ToListAsync(cancellationToken);
    var destination = selected.SingleOrDefault();
    if (destination is null) return null;
    await dbContext.Entry(destination).ReloadAsync(cancellationToken);
    if (destination.IsArchived) return destination;
    if (archivedAt.HasValue) destination.Archive(archivedAt.Value);
    else destination.SetEnabled(enabled);
    var deliveries = await dbContext.Deliveries.FromSqlInterpolated($"""
        SELECT * FROM "Deliveries" WHERE "DestinationId" = {destinationId}
          AND "Status" IN ('Pending', 'Retrying', 'Paused') ORDER BY "Id" FOR UPDATE
        """).ToListAsync(cancellationToken);
    foreach (var delivery in deliveries)
    {
      await dbContext.Entry(delivery).ReloadAsync(cancellationToken);
      if (enabled)
      {
        await dbContext.Entry(delivery).Collection(value => value.Attempts).LoadAsync(cancellationToken);
        delivery.Resume();
      }
      else delivery.Pause();
    }
    await dbContext.SaveChangesAsync(cancellationToken);
    await HistoryNotifications.OrganizationChanged(dbContext, organizationId, cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return destination;
  }

  public async Task<IReadOnlyList<ProtectedSecret>> GetSigningSecrets(
      Guid destinationId, DateTimeOffset now, CancellationToken cancellationToken)
  {
    // Do not use the Destination tracked during claim: rotation may have committed since then.
    var destination = await dbContext.Destinations.AsNoTracking()
        .SingleAsync(value => value.Id == destinationId, cancellationToken);
    var secrets = new List<ProtectedSecret> { new(destination.EncryptedSigningSecret, destination.EncryptionKeyVersion) };
    if (destination.PreviousSigningSecretExpiresAt > now)
      secrets.Add(new(destination.PreviousEncryptedSigningSecret!, destination.PreviousEncryptionKeyVersion!));
    return secrets;
  }

  public async Task<Destination?> RotateSigningSecret(Guid organizationId, Guid projectId, Guid destinationId,
      ProtectedSecret secret, DateTimeOffset? previousSecretExpiresAt, CancellationToken cancellationToken)
  {
    await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
    // Serialize rotations so an overlapping rotation cannot resurrect a revoked secret.
    var selected = await dbContext.Destinations.FromSqlInterpolated($"""
        SELECT d.* FROM "Destinations" d
        JOIN "Projects" p ON p."Id" = d."ProjectId"
        WHERE d."Id" = {destinationId} AND d."ProjectId" = {projectId}
          AND p."OrganizationId" = {organizationId}
        FOR UPDATE OF d
        """).ToListAsync(cancellationToken);
    var destination = selected.SingleOrDefault();
    if (destination is null) return null;
    // Also refresh a previously tracked Destination while holding the row lock.
    await dbContext.Entry(destination).ReloadAsync(cancellationToken);
    destination.RotateSigningSecret(secret.Ciphertext, secret.KeyVersion, previousSecretExpiresAt);
    await dbContext.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return destination;
  }
}
