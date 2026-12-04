using Delivr.Domain.ValueObjects;

namespace Delivr.Domain.Entities;

public sealed class Destination : IHasTimestamps
{
  public Guid Id { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset UpdatedAt { get; set; }
  public Guid ProjectId { get; set; }
  public Project Project { get; set; } = null!;
  public DestinationName Name { get; private set; } = null!;
  public DestinationUrl Url { get; private set; } = null!;
  public byte[] EncryptedSigningSecret { get; private set; } = [];
  public string EncryptionKeyVersion { get; private set; } = null!;
  public byte[]? PreviousEncryptedSigningSecret { get; private set; }
  public string? PreviousEncryptionKeyVersion { get; private set; }
  public DateTimeOffset? PreviousSigningSecretExpiresAt { get; private set; }
  public bool IsEnabled { get; private set; } = true;
  public DateTimeOffset? ArchivedAt { get; private set; }
  public bool IsArchived => ArchivedAt.HasValue;
  public string? SimulatorMode { get; private set; }

  public Destination(
      Guid projectId,
      DestinationName name,
      DestinationUrl url,
      byte[] encryptedSigningSecret,
      string encryptionKeyVersion,
      SimulatorMode? simulatorMode = null)
  {
    Id = Guid.CreateVersion7();
    ProjectId = projectId;
    Name = name;
    Url = url;
    EncryptedSigningSecret = encryptedSigningSecret;
    EncryptionKeyVersion = encryptionKeyVersion;
    SimulatorMode = simulatorMode?.Value;
  }

  public void Update(DestinationName name, DestinationUrl url)
  {
    if (IsArchived) return;
    Name = name;
    Url = url;
  }

  public void SetEnabled(bool enabled)
  {
    if (!IsArchived) IsEnabled = enabled;
  }

  public void Archive(DateTimeOffset archivedAt)
  {
    ArchivedAt ??= archivedAt;
    IsEnabled = false;
  }

  public void RotateSigningSecret(byte[] ciphertext, string keyVersion, DateTimeOffset? previousSecretExpiresAt)
  {
    if (IsArchived) return;
    PreviousEncryptedSigningSecret = previousSecretExpiresAt.HasValue ? EncryptedSigningSecret : null;
    PreviousEncryptionKeyVersion = previousSecretExpiresAt.HasValue ? EncryptionKeyVersion : null;
    PreviousSigningSecretExpiresAt = previousSecretExpiresAt;
    EncryptedSigningSecret = ciphertext;
    EncryptionKeyVersion = keyVersion;
  }

  private Destination() { }
}
