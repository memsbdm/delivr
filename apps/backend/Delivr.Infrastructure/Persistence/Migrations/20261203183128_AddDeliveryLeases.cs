using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddDeliveryLeases : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropIndex(
          name: "IX_Deliveries_DestinationId",
          table: "Deliveries");

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "LeaseExpiresAt",
          table: "Deliveries",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<Guid>(
          name: "LeaseToken",
          table: "Deliveries",
          type: "uuid",
          nullable: true);

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_DestinationId_Status_LeaseExpiresAt",
          table: "Deliveries",
          columns: new[] { "DestinationId", "Status", "LeaseExpiresAt" });

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_Status_LeaseExpiresAt",
          table: "Deliveries",
          columns: new[] { "Status", "LeaseExpiresAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropIndex(
          name: "IX_Deliveries_DestinationId_Status_LeaseExpiresAt",
          table: "Deliveries");

      migrationBuilder.DropIndex(
          name: "IX_Deliveries_Status_LeaseExpiresAt",
          table: "Deliveries");

      migrationBuilder.DropColumn(
          name: "LeaseExpiresAt",
          table: "Deliveries");

      migrationBuilder.DropColumn(
          name: "LeaseToken",
          table: "Deliveries");

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_DestinationId",
          table: "Deliveries",
          column: "DestinationId");
    }
  }
}
