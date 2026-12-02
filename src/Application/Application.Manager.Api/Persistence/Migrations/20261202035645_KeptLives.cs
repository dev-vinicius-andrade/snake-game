using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KeptLives : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kept_lives",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    origin = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    document = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    abandon_report = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: true),
                    kept_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    outcome = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kept_lives", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kept_lives_outcome_expires_at",
                table: "kept_lives",
                columns: new[] { "outcome", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_kept_lives_owner_key_outcome",
                table: "kept_lives",
                columns: new[] { "owner_key", "outcome" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kept_lives");
        }
    }
}
