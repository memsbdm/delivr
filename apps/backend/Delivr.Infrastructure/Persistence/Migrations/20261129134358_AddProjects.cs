using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861 // EF Core generates inline index column arrays.

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddProjects : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.CreateTable(
          name: "Projects",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
            ArchivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Projects", x => x.Id);
            table.ForeignKey(
                      name: "FK_Projects_Organizations_OrganizationId",
                      column: x => x.OrganizationId,
                      principalTable: "Organizations",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_Projects_OrganizationId_Id",
          table: "Projects",
          columns: new[] { "OrganizationId", "Id" });

      migrationBuilder.CreateIndex(
          name: "IX_Projects_OrganizationId_NormalizedName",
          table: "Projects",
          columns: new[] { "OrganizationId", "NormalizedName" },
          unique: true,
          filter: "\"ArchivedAt\" IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "Projects");
    }
  }
}
#pragma warning restore CA1861
