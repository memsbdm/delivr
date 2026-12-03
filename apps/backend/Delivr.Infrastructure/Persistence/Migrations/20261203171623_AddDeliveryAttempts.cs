using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddDeliveryAttempts : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropIndex(
          name: "IX_Deliveries_Status_CreatedAt",
          table: "Deliveries");

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "NextAttemptAt",
          table: "Deliveries",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.Sql("""
                UPDATE "Deliveries" SET "NextAttemptAt" = "CreatedAt" WHERE "Status" = 'Pending';
                """);

      migrationBuilder.CreateTable(
          name: "Attempts",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            DeliveryId = table.Column<Guid>(type: "uuid", nullable: false),
            Number = table.Column<int>(type: "integer", nullable: false),
            StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            DurationMs = table.Column<double>(type: "double precision", nullable: true),
            StatusCode = table.Column<int>(type: "integer", nullable: true),
            Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
            Error = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
            ResponseHeaders = table.Column<string>(type: "jsonb", nullable: false),
            ResponseExcerpt = table.Column<byte[]>(type: "bytea", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Attempts", x => x.Id);
            table.ForeignKey(
                      name: "FK_Attempts_Deliveries_DeliveryId",
                      column: x => x.DeliveryId,
                      principalTable: "Deliveries",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_Status_NextAttemptAt",
          table: "Deliveries",
          columns: new[] { "Status", "NextAttemptAt" });

      migrationBuilder.CreateIndex(
          name: "IX_Attempts_DeliveryId_Number",
          table: "Attempts",
          columns: new[] { "DeliveryId", "Number" },
          unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "Attempts");

      migrationBuilder.DropIndex(
          name: "IX_Deliveries_Status_NextAttemptAt",
          table: "Deliveries");

      migrationBuilder.DropColumn(
          name: "NextAttemptAt",
          table: "Deliveries");

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_Status_CreatedAt",
          table: "Deliveries",
          columns: new[] { "Status", "CreatedAt" });
    }
  }
}
