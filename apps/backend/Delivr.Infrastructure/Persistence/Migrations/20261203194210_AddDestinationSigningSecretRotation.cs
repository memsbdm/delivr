using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddDestinationSigningSecretRotation : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddColumn<byte[]>(
          name: "PreviousEncryptedSigningSecret",
          table: "Destinations",
          type: "bytea",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "PreviousEncryptionKeyVersion",
          table: "Destinations",
          type: "character varying(100)",
          maxLength: 100,
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "PreviousSigningSecretExpiresAt",
          table: "Destinations",
          type: "timestamp with time zone",
          nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropColumn(
          name: "PreviousEncryptedSigningSecret",
          table: "Destinations");

      migrationBuilder.DropColumn(
          name: "PreviousEncryptionKeyVersion",
          table: "Destinations");

      migrationBuilder.DropColumn(
          name: "PreviousSigningSecretExpiresAt",
          table: "Destinations");
    }
  }
}
