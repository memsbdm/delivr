using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddEventsAndDeliveries : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.CreateTable(
          name: "Events",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            SourceId = table.Column<Guid>(type: "uuid", nullable: false),
            ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            Body = table.Column<byte[]>(type: "bytea", nullable: false),
            ContentType = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
            Headers = table.Column<string>(type: "jsonb", nullable: false),
            IdempotencyKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Events", x => x.Id);
            table.ForeignKey(
                      name: "FK_Events_Sources_SourceId",
                      column: x => x.SourceId,
                      principalTable: "Sources",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Restrict);
          });

      migrationBuilder.CreateTable(
          name: "Deliveries",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            EventId = table.Column<Guid>(type: "uuid", nullable: false),
            DestinationId = table.Column<Guid>(type: "uuid", nullable: false),
            Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Deliveries", x => x.Id);
            table.ForeignKey(
                      name: "FK_Deliveries_Destinations_DestinationId",
                      column: x => x.DestinationId,
                      principalTable: "Destinations",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Restrict);
            table.ForeignKey(
                      name: "FK_Deliveries_Events_EventId",
                      column: x => x.EventId,
                      principalTable: "Events",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_DestinationId",
          table: "Deliveries",
          column: "DestinationId");

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_EventId_DestinationId",
          table: "Deliveries",
          columns: new[] { "EventId", "DestinationId" });

      migrationBuilder.CreateIndex(
          name: "IX_Deliveries_Status_CreatedAt",
          table: "Deliveries",
          columns: new[] { "Status", "CreatedAt" });

      migrationBuilder.CreateIndex(
          name: "IX_Events_ReceivedAt_Id",
          table: "Events",
          columns: new[] { "ReceivedAt", "Id" });

      migrationBuilder.CreateIndex(
          name: "IX_Events_SourceId_IdempotencyKey",
          table: "Events",
          columns: new[] { "SourceId", "IdempotencyKey" },
          unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "Deliveries");

      migrationBuilder.DropTable(
          name: "Events");
    }
  }
}
