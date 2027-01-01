using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nethra.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SmallAdditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HistoryDays",
                table: "Settings",
                type: "integer",
                nullable: false,
                defaultValue: 365);

            migrationBuilder.AddColumn<int>(
                name: "SpeedTestHours",
                table: "Settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "Tags",
                table: "Devices",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'"); // Existing rows need a value.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HistoryDays",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "SpeedTestHours",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Tags",
                table: "Devices");
        }
    }
}
