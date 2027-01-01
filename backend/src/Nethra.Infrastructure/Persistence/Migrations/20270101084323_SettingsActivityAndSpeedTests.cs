using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nethra.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SettingsActivityAndSpeedTests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int[]>(
                name: "Sources",
                table: "Scans",
                type: "integer[]",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeviceObservations",
                columns: table => new
                {
                    ScanId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceObservations", x => new { x.ScanId, x.DeviceId });
                    table.ForeignKey(
                        name: "FK_DeviceObservations_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceObservations_Scans_ScanId",
                        column: x => x.ScanId,
                        principalTable: "Scans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    QuickScanSeconds = table.Column<int>(type: "integer", nullable: false),
                    FullScanSeconds = table.Column<int>(type: "integer", nullable: false),
                    OfflineThreshold = table.Column<int>(type: "integer", nullable: false),
                    ServiceInspectionEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SpeedTests",
                columns: table => new
                {
                    ScanId = table.Column<Guid>(type: "uuid", nullable: false),
                    MeasuredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DownloadMbps = table.Column<double>(type: "double precision", nullable: false),
                    UploadMbps = table.Column<double>(type: "double precision", nullable: false),
                    LatencyMs = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpeedTests", x => x.ScanId);
                    table.ForeignKey(
                        name: "FK_SpeedTests_Scans_ScanId",
                        column: x => x.ScanId,
                        principalTable: "Scans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceObservations_DeviceId",
                table: "DeviceObservations",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceObservations_ObservedAt",
                table: "DeviceObservations",
                column: "ObservedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeviceObservations");

            migrationBuilder.DropTable(
                name: "Settings");

            migrationBuilder.DropTable(
                name: "SpeedTests");

            migrationBuilder.DropColumn(
                name: "Sources",
                table: "Scans");
        }
    }
}
