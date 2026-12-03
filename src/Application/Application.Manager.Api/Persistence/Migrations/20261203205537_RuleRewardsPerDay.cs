using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RuleRewardsPerDay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "rule_coins_on",
                table: "wallets",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "rule_coins_today",
                table: "wallets",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "rule_xp_on",
                table: "progress",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "rule_xp_today",
                table: "progress",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rule_coins_on",
                table: "wallets");

            migrationBuilder.DropColumn(
                name: "rule_coins_today",
                table: "wallets");

            migrationBuilder.DropColumn(
                name: "rule_xp_on",
                table: "progress");

            migrationBuilder.DropColumn(
                name: "rule_xp_today",
                table: "progress");
        }
    }
}
