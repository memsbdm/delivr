using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddDemoSessions : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddColumn<string>(
          name: "SimulatorMode",
          table: "Destinations",
          type: "character varying(20)",
          maxLength: 20,
          nullable: true);

      migrationBuilder.CreateTable(
          name: "DemoRateWindows",
          columns: table => new
          {
            Key = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
            ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            Count = table.Column<int>(type: "integer", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_DemoRateWindows", x => x.Key);
          });

      migrationBuilder.CreateTable(
          name: "DemoSessions",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
            ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_DemoSessions", x => x.Id);
            table.ForeignKey(
                      name: "FK_DemoSessions_Organizations_OrganizationId",
                      column: x => x.OrganizationId,
                      principalTable: "Organizations",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_DemoRateWindows_ExpiresAt",
          table: "DemoRateWindows",
          column: "ExpiresAt");

      migrationBuilder.CreateIndex(
          name: "IX_DemoSessions_ExpiresAt",
          table: "DemoSessions",
          column: "ExpiresAt");

      migrationBuilder.CreateIndex(
          name: "IX_DemoSessions_OrganizationId",
          table: "DemoSessions",
          column: "OrganizationId",
          unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "DemoRateWindows");

      migrationBuilder.DropTable(
          name: "DemoSessions");

      migrationBuilder.DropColumn(
          name: "SimulatorMode",
          table: "Destinations");
    }
  }
}
