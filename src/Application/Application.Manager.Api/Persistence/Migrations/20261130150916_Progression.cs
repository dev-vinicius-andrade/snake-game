using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Progression : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "progress",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xp = table.Column<long>(type: "bigint", nullable: false),
                    last_daily_on = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_progress", x => x.account_id);
                });

            // Hand-written: what every account earned before experience existed, by the rule of XpRules on the totals it has
            // (kind 0 is a counter): a food in 2, 15 a kill, 30 a feat of an event, a second in 12, and 100 an achievement. The cap of a
            // life and the daily experience cannot be known from totals and are left out. People and bot snakes alike.
            migrationBuilder.Sql(@"
INSERT INTO progress (account_id, xp, last_daily_on, version)
SELECT earned.account_id, earned.xp, NULL, 1
FROM (
    SELECT totals.account_id,
           COALESCE(totals.played, 0) + 100 * COALESCE(unlocks.unlocked, 0) AS xp
    FROM (
        SELECT account_id,
               SUM(CASE WHEN key = 'foods' THEN value ELSE 0 END) / 2
             + SUM(CASE WHEN key = 'kills' THEN value ELSE 0 END) * 15
             + SUM(CASE WHEN key IN ('bounties', 'mazePrizes', 'zonesSurvived', 'bossKills') THEN value ELSE 0 END) * 30
             + SUM(CASE WHEN key = 'playSeconds' THEN value ELSE 0 END) / 12 AS played
        FROM stat_values
        WHERE kind = 0
        GROUP BY account_id
    ) totals
    LEFT JOIN (
        SELECT account_id, COUNT(*) AS unlocked FROM unlocked_achievements GROUP BY account_id
    ) unlocks ON unlocks.account_id = totals.account_id
) earned
WHERE earned.xp > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "progress");
        }
    }
}
