using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nethra.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConnectionMonitor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ConnectionMonitorEnabled",
                table: "Settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "DeviceId",
                table: "Alerts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "NetworkId",
                table: "Alerts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql("""UPDATE "Alerts" a SET "NetworkId" = d."NetworkId" FROM "Devices" d WHERE d."Id" = a."DeviceId";""");

            migrationBuilder.CreateTable(
                name: "ConnectionSamples",
                columns: table => new
                {
                    NetworkId = table.Column<Guid>(type: "uuid", nullable: false),
                    MeasuredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GatewayMs = table.Column<double>(type: "double precision", nullable: true),
                    InternetMs = table.Column<double>(type: "double precision", nullable: true),
                    DnsMs = table.Column<double>(type: "double precision", nullable: true),
                    GatewaySeen = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConnectionSamples", x => new { x.NetworkId, x.MeasuredAt });
                    table.ForeignKey(
                        name: "FK_ConnectionSamples_Networks_NetworkId",
                        column: x => x.NetworkId,
                        principalTable: "Networks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Outages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NetworkId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastFailedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Outages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Outages_Networks_NetworkId",
                        column: x => x.NetworkId,
                        principalTable: "Networks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_NetworkId",
                table: "Alerts",
                column: "NetworkId");

            migrationBuilder.CreateIndex(
                name: "IX_Outages_NetworkId_StartedAt",
                table: "Outages",
                columns: new[] { "NetworkId", "StartedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_Networks_NetworkId",
                table: "Alerts",
                column: "NetworkId",
                principalTable: "Networks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The older version cannot store an alert without a device.
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "DeviceId" IS NULL;""");

            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_Networks_NetworkId",
                table: "Alerts");

            migrationBuilder.DropTable(
                name: "ConnectionSamples");

            migrationBuilder.DropTable(
                name: "Outages");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_NetworkId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ConnectionMonitorEnabled",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "NetworkId",
                table: "Alerts");

            migrationBuilder.AlterColumn<Guid>(
                name: "DeviceId",
                table: "Alerts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
