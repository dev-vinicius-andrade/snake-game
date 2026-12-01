using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Vault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "world_event_vault",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    min_interval_seconds = table.Column<int>(type: "integer", nullable: false),
                    max_interval_seconds = table.Column<int>(type: "integer", nullable: false),
                    lifetime_seconds = table.Column<int>(type: "integer", nullable: false),
                    hit_points = table.Column<int>(type: "integer", nullable: false),
                    size = table.Column<int>(type: "integer", nullable: false),
                    min_players = table.Column<int>(type: "integer", nullable: false),
                    pot_mass = table.Column<long>(type: "bigint", nullable: false),
                    foods_credit = table.Column<int>(type: "integer", nullable: false),
                    grants_perk = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_world_event_vault", x => x.id);
                });

            // No foreign key from grants_perk to perks, on purpose: the manager that runs today does not know this table and empties the
            // perks whenever it saves; a key would make its saves fail once the vault names a perk. The perk is checked when a config is saved.

            // A database with a saved config gets the vault at its defaults (the values of VaultOptions when this was written), so nothing
            // is missing until an admin saves. Rooms and rewards: none, so world_event_rooms and world_event_rewards need no rows. On an empty
            // database this row is cleared and rewritten when the store seeds the config; a manager that does not know the table leaves it be.
            migrationBuilder.InsertData(
                table: "world_event_vault",
                columns: new[]
                {
                    "id", "enabled", "min_interval_seconds", "max_interval_seconds", "lifetime_seconds", "hit_points", "size", "min_players",
                    "pot_mass", "foods_credit", "grants_perk"
                },
                values: new object[] { 1, true, 180, 420, 90, 40, 60, 2, 160L, 15, null });

            // The vault takes the place of the maze: the stored config switches the maze off. One statement, and a no-op on a database
            // without the maze row (or with the maze already off). When it did switch it off it also gives the config a new revision, so
            // the managers and game servers that are running (which apply a revision they have not seen) take the change within seconds,
            // without a save or a restart. The manager that runs today reads these two tables as it always did.
            migrationBuilder.Sql(
                """
                WITH maze AS (UPDATE world_event_maze SET enabled = false WHERE id = 1 AND enabled RETURNING id)
                UPDATE gameplay_settings SET revision = md5(random()::text || clock_timestamp()::text)
                WHERE id = 1 AND EXISTS (SELECT 1 FROM maze);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The maze stays off: Down does not switch it back on, since nothing says it was on before Up, and an administrator may have
            // chosen since. Switch it on in the admin page if it is wanted.

            // The vault's rooms and rewards are rows of shared tables (no foreign key to the vault): drop them too, or a later Up would see
            // stale ones.
            migrationBuilder.Sql("DELETE FROM world_event_rooms WHERE event = 'vault';");
            migrationBuilder.Sql("DELETE FROM world_event_rewards WHERE event = 'vault';");

            migrationBuilder.DropTable(
                name: "world_event_vault");
        }
    }
}
