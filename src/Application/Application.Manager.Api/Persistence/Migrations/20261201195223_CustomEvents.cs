using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Application.Manager.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "custom_events",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name_en = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name_pt = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    icon = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    colour = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    sound = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    tint_colour = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    tint_alpha = table.Column<double>(type: "double precision", nullable: true),
                    banner_en = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    banner_pt = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    text_en = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    text_pt = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    definition = table.Column<string>(type: "jsonb", nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false),
                    script = table.Column<string>(type: "text", nullable: true),
                    danger = table.Column<int>(type: "integer", nullable: false),
                    cost_bytes = table.Column<int>(type: "integer", nullable: false),
                    stat_key_wins = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    stat_key_plays = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    days_of_week = table.Column<int>(type: "integer", nullable: true),
                    time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    stop_at_end = table.Column<bool>(type: "boolean", nullable: false),
                    interval_scale = table.Column<double>(type: "double precision", nullable: true),
                    copied_from = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_custom_events", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "custom_events");
        }
    }
}
