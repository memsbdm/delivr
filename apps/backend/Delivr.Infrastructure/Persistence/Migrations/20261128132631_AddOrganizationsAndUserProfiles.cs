using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivr.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddOrganizationsAndUserProfiles : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.CreateTable(
          name: "Organizations",
          columns: table => new
          {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_Organizations", x => x.Id);
          });

      migrationBuilder.AddColumn<string>(
          name: "FullName",
          table: "Users",
          type: "character varying(100)",
          maxLength: 100,
          nullable: true);

      migrationBuilder.AddColumn<Guid>(
          name: "OrganizationId",
          table: "Users",
          type: "uuid",
          nullable: true);

      migrationBuilder.Sql(
          """
                INSERT INTO "Organizations" ("Id", "CreatedAt", "UpdatedAt")
                SELECT "Id", "CreatedAt", "UpdatedAt" FROM "Users";

                UPDATE "Users"
                SET "OrganizationId" = "Id",
                    "FullName" = left(split_part("Email", '@', 1), 100);
                """);

      migrationBuilder.AlterColumn<string>(
          name: "FullName",
          table: "Users",
          type: "character varying(100)",
          maxLength: 100,
          nullable: false,
          oldClrType: typeof(string),
          oldType: "character varying(100)",
          oldMaxLength: 100,
          oldNullable: true);

      migrationBuilder.AlterColumn<Guid>(
          name: "OrganizationId",
          table: "Users",
          type: "uuid",
          nullable: false,
          oldClrType: typeof(Guid),
          oldType: "uuid",
          oldNullable: true);

      migrationBuilder.CreateIndex(
          name: "IX_Users_OrganizationId",
          table: "Users",
          column: "OrganizationId",
          unique: true);

      migrationBuilder.AddForeignKey(
          name: "FK_Users_Organizations_OrganizationId",
          table: "Users",
          column: "OrganizationId",
          principalTable: "Organizations",
          principalColumn: "Id",
          onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropForeignKey(
          name: "FK_Users_Organizations_OrganizationId",
          table: "Users");

      migrationBuilder.DropTable(
          name: "Organizations");

      migrationBuilder.DropIndex(
          name: "IX_Users_OrganizationId",
          table: "Users");

      migrationBuilder.DropColumn(
          name: "FullName",
          table: "Users");

      migrationBuilder.DropColumn(
          name: "OrganizationId",
          table: "Users");
    }
  }
}
