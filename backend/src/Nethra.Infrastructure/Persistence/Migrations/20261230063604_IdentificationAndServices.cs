using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nethra.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdentificationAndServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TargetDeviceId",
                table: "Scans",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdvertisedManufacturer",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdvertisedName",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "AdvertisedServices",
                table: "Devices",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'"); // Existing rows need a value.

            migrationBuilder.AddColumn<string>(
                name: "Model",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<List<int>>(
                name: "OpenTcpPorts",
                table: "Devices",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{}'"); // Existing rows need a value.

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ServicesInspectedAt",
                table: "Devices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Scans_TargetDeviceId",
                table: "Scans",
                column: "TargetDeviceId");

            migrationBuilder.AddForeignKey(
                name: "FK_Scans_Devices_TargetDeviceId",
                table: "Scans",
                column: "TargetDeviceId",
                principalTable: "Devices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Scans_Devices_TargetDeviceId",
                table: "Scans");

            migrationBuilder.DropIndex(
                name: "IX_Scans_TargetDeviceId",
                table: "Scans");

            migrationBuilder.DropColumn(
                name: "TargetDeviceId",
                table: "Scans");

            migrationBuilder.DropColumn(
                name: "AdvertisedManufacturer",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "AdvertisedName",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "AdvertisedServices",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Model",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "OpenTcpPorts",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "ServicesInspectedAt",
                table: "Devices");
        }
    }
}
