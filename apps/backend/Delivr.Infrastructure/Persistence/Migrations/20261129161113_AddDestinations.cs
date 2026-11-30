using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861 // EF Core generates inline index column arrays.

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddDestinations : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.CreateTable(
          name: "Destinations",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
            Url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
            EncryptedSigningSecret = table.Column<byte[]>(type: "bytea", nullable: false),
            EncryptionKeyVersion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
            IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
            ArchivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Destinations", x => x.Id);
            table.ForeignKey(
                      name: "FK_Destinations_Projects_ProjectId",
                      column: x => x.ProjectId,
                      principalTable: "Projects",
                      principalColumn: "Id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateIndex(
          name: "IX_Destinations_ProjectId_Id",
          table: "Destinations",
          columns: new[] { "ProjectId", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "Destinations");
    }
  }
}
