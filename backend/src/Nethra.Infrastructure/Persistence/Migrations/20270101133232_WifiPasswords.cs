using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nethra.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WifiPasswords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WifiHelperKeyHash",
                table: "Settings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WifiPasswordsEnabled",
                table: "Settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WifiHelperKeyHash",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "WifiPasswordsEnabled",
                table: "Settings");
        }
    }
}
