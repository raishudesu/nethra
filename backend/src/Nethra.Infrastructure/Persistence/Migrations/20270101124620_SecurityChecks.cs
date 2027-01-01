using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nethra.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SecurityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "AcceptedGatewayMacs",
                table: "Networks",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'"); // Existing rows need a value.

            migrationBuilder.AddColumn<List<int>>(
                name: "BaselineTcpPorts",
                table: "Devices",
                type: "integer[]",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "Alerts",
                type: "text",
                nullable: true);

            // What is known now is the starting point, so the upgrade itself gives no alert.
            migrationBuilder.Sql("""UPDATE "Networks" SET "AcceptedGatewayMacs" = ARRAY["GatewayMac"] WHERE "GatewayMac" IS NOT NULL;""");
            migrationBuilder.Sql("""UPDATE "Devices" SET "BaselineTcpPorts" = "OpenTcpPorts" WHERE "ServicesInspectedAt" IS NOT NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The older version does not know these types and could not read the list.
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "Type" IN ('NewOpenPorts', 'RouterChanged');""");

            migrationBuilder.DropColumn(
                name: "AcceptedGatewayMacs",
                table: "Networks");

            migrationBuilder.DropColumn(
                name: "BaselineTcpPorts",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Detail",
                table: "Alerts");
        }
    }
}
