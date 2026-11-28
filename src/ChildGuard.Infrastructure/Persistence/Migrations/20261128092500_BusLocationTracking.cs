using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChildGuard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BusLocationTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "RouteStops",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "RouteStops",
                type: "double",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BusLocationPoints",
                columns: table => new
                {
                    BusLocationPointId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    BusTripId = table.Column<int>(type: "int", nullable: false),
                    BusId = table.Column<int>(type: "int", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Latitude = table.Column<double>(type: "double", nullable: false),
                    Longitude = table.Column<double>(type: "double", nullable: false),
                    AccuracyMeters = table.Column<double>(type: "double", nullable: true),
                    SpeedMps = table.Column<double>(type: "double", nullable: true),
                    HeadingDegrees = table.Column<double>(type: "double", nullable: true),
                    Flag = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusLocationPoints", x => x.BusLocationPointId);
                    table.ForeignKey(
                        name: "FK_BusLocationPoints_BusTrips_BusTripId",
                        column: x => x.BusTripId,
                        principalTable: "BusTrips",
                        principalColumn: "BusTripId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BusLocationPoints_Buses_BusId",
                        column: x => x.BusId,
                        principalTable: "Buses",
                        principalColumn: "BusId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_BusLocationPoints_BusId_RecordedAt",
                table: "BusLocationPoints",
                columns: new[] { "BusId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BusLocationPoints_BusTripId_Flag_RecordedAt",
                table: "BusLocationPoints",
                columns: new[] { "BusTripId", "Flag", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BusLocationPoints_BusTripId_RecordedAt",
                table: "BusLocationPoints",
                columns: new[] { "BusTripId", "RecordedAt" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusLocationPoints");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "RouteStops");
        }
    }
}
