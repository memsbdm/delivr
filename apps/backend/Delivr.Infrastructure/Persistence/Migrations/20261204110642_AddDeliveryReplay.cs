using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddDeliveryReplay : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddColumn<Guid>(
          name: "ReplayedFromDeliveryId",
          table: "Deliveries",
          type: "uuid",
          nullable: true);

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_ReplayedFromDeliveryId",
          table: "Deliveries",
          column: "ReplayedFromDeliveryId");

      migrationBuilder.AddForeignKey(
          name: "FK_Deliveries_Deliveries_ReplayedFromDeliveryId",
          table: "Deliveries",
          column: "ReplayedFromDeliveryId",
          principalTable: "Deliveries",
          principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropForeignKey(
          name: "FK_Deliveries_Deliveries_ReplayedFromDeliveryId",
          table: "Deliveries");

      migrationBuilder.DropIndex(
          name: "IX_Deliveries_ReplayedFromDeliveryId",
          table: "Deliveries");

      migrationBuilder.DropColumn(
          name: "ReplayedFromDeliveryId",
          table: "Deliveries");
    }
  }
}
