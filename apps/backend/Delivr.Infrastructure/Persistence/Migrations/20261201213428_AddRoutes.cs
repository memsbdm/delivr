using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861 // EF Core generates inline index column arrays.

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddRoutes : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddUniqueConstraint(
          name: "AK_Sources_ProjectId_Id",
          table: "Sources",
          columns: new[] { "ProjectId", "Id" });

      migrationBuilder.AddUniqueConstraint(
          name: "AK_Destinations_ProjectId_Id",
          table: "Destinations",
          columns: new[] { "ProjectId", "Id" });

      migrationBuilder.CreateTable(
          name: "Routes",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
            SourceId = table.Column<Guid>(type: "uuid", nullable: false),
            DestinationId = table.Column<Guid>(type: "uuid", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Routes", x => x.Id);
            table.ForeignKey(
                      name: "FK_Routes_Destinations_ProjectId_DestinationId",
                      columns: x => new { x.ProjectId, x.DestinationId },
                      principalTable: "Destinations",
                      principalColumns: new[] { "ProjectId", "Id" },
                      onDelete: ReferentialAction.Cascade);
            table.ForeignKey(
                      name: "FK_Routes_Projects_ProjectId",
                      column: x => x.ProjectId,
                      principalTable: "Projects",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
            table.ForeignKey(
                      name: "FK_Routes_Sources_ProjectId_SourceId",
                      columns: x => new { x.ProjectId, x.SourceId },
                      principalTable: "Sources",
                      principalColumns: new[] { "ProjectId", "Id" },
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_Routes_ProjectId_DestinationId",
          table: "Routes",
          columns: new[] { "ProjectId", "DestinationId" });

      migrationBuilder.CreateIndex(
          name: "IX_Routes_ProjectId_SourceId_DestinationId",
          table: "Routes",
          columns: new[] { "ProjectId", "SourceId", "DestinationId" },
          unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "Routes");

      migrationBuilder.DropUniqueConstraint(
          name: "AK_Sources_ProjectId_Id",
          table: "Sources");

      migrationBuilder.DropUniqueConstraint(
          name: "AK_Destinations_ProjectId_Id",
          table: "Destinations");
    }
  }
}
