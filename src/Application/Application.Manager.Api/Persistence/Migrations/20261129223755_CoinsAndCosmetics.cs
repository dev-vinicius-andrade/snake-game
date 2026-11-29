using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CoinsAndCosmetics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cosmetics",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    price = table.Column<int>(type: "integer", nullable: false),
                    colors = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cosmetics", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wallets",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    coins = table.Column<long>(type: "bigint", nullable: false),
                    last_daily_on = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallets", x => x.account_id);
                });

            migrationBuilder.CreateTable(
                name: "cosmetic_texts",
                columns: table => new
                {
                    cosmetic_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    locale = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cosmetic_texts", x => new { x.cosmetic_id, x.locale });
                    table.ForeignKey(
                        name: "fk_cosmetic_texts_cosmetics",
                        column: x => x.cosmetic_id,
                        principalTable: "cosmetics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "equipped_cosmetics",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    cosmetic_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_equipped_cosmetics", x => new { x.account_id, x.kind });
                    table.ForeignKey(
                        name: "fk_equipped_cosmetics_cosmetics",
                        column: x => x.cosmetic_id,
                        principalTable: "cosmetics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "owned_cosmetics",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cosmetic_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    bought_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_owned_cosmetics", x => new { x.account_id, x.cosmetic_id });
                    table.ForeignKey(
                        name: "fk_owned_cosmetics_cosmetics",
                        column: x => x.cosmetic_id,
                        principalTable: "cosmetics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_equipped_cosmetics_cosmetic_id",
                table: "equipped_cosmetics",
                column: "cosmetic_id");

            migrationBuilder.CreateIndex(
                name: "ix_owned_cosmetics_cosmetic_id",
                table: "owned_cosmetics",
                column: "cosmetic_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cosmetic_texts");

            migrationBuilder.DropTable(
                name: "equipped_cosmetics");

            migrationBuilder.DropTable(
                name: "owned_cosmetics");

            migrationBuilder.DropTable(
                name: "wallets");

            migrationBuilder.DropTable(
                name: "cosmetics");
        }
    }
}
