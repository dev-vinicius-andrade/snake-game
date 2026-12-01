using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TighterShotSpread : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // No change of schema. The shots of a volley now leave side by side and only lean a little apart, and the default angle between
            // them went from 12 to 3 degrees (PerkOptions.ShotSpreadDegrees). A stored config that still has the old default takes the new
            // one; a value an admin chose is left alone. When it did change, the config gets a new revision, so the managers and game
            // servers that are running take it within seconds, without a save or a restart. A no-op on a database without a saved config.
            migrationBuilder.Sql(
                """
                WITH spread AS (UPDATE gameplay_settings SET shot_spread_degrees = 3 WHERE id = 1 AND shot_spread_degrees = 12 RETURNING id)
                UPDATE gameplay_settings SET revision = md5(random()::text || clock_timestamp()::text)
                WHERE id = 1 AND EXISTS (SELECT 1 FROM spread);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to take back: which stored value was the old default is not known any more.
        }
    }
}
