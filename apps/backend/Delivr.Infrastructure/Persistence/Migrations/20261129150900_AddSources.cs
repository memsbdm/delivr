using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861 // EF Core generates inline index column arrays.

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddSources : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.CreateTable(
          name: "Sources",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
            RoutingKey = table.Column<string>(type: "character varying(43)", maxLength: 43, nullable: false),
            PreviousRoutingKey = table.Column<string>(type: "character varying(43)", maxLength: 43, nullable: true),
            PreviousRoutingKeyExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
            ArchivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Sources", x => x.Id);
            table.ForeignKey(
                      name: "FK_Sources_Projects_ProjectId",
                      column: x => x.ProjectId,
                      principalTable: "Projects",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_Sources_PreviousRoutingKey",
          table: "Sources",
          column: "PreviousRoutingKey",
          unique: true);

      migrationBuilder.CreateIndex(
          name: "IX_Sources_ProjectId_Id",
          table: "Sources",
          columns: new[] { "ProjectId", "Id" });

      migrationBuilder.CreateIndex(
          name: "IX_Sources_RoutingKey",
          table: "Sources",
          column: "RoutingKey",
          unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "Sources");
    }
  }
}
#pragma warning restore CA1861
