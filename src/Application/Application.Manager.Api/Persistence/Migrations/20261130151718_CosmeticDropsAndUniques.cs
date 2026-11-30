using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CosmeticDropsAndUniques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "available_until",
                table: "cosmetics",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_unique",
                table: "cosmetics",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "cosmetic_claims",
                columns: table => new
                {
                    cosmetic_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cosmetic_claims", x => x.cosmetic_id);
                    table.ForeignKey(
                        name: "fk_cosmetic_claims_cosmetics",
                        column: x => x.cosmetic_id,
                        principalTable: "cosmetics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cosmetic_claims");

            migrationBuilder.DropColumn(
                name: "available_until",
                table: "cosmetics");

            migrationBuilder.DropColumn(
                name: "is_unique",
                table: "cosmetics");
        }
    }
}
