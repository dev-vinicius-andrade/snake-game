using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RuleRewardsDayIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_wallets_rule_coins_on",
                table: "wallets",
                column: "rule_coins_on");

            migrationBuilder.CreateIndex(
                name: "ix_progress_rule_xp_on",
                table: "progress",
                column: "rule_xp_on");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_wallets_rule_coins_on",
                table: "wallets");

            migrationBuilder.DropIndex(
                name: "ix_progress_rule_xp_on",
                table: "progress");
        }
    }
}
