using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChildGuard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DriverTrips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "CreatedByAdminId",
                table: "VerificationSessions",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "DriverId",
                table: "VerificationSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TripHandoverId",
                table: "VerificationSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "RouteStops",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "BusTripId",
                table: "JourneyEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailedLoginCount",
                table: "Drivers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntil",
                table: "Drivers",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LoginEnabled",
                table: "Drivers",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PasswordHash",
                table: "Drivers",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BusTrips",
                columns: table => new
                {
                    BusTripId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    BusId = table.Column<int>(type: "int", nullable: false),
                    RouteId = table.Column<int>(type: "int", nullable: false),
                    DriverId = table.Column<int>(type: "int", nullable: false),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    PausedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    OnboardAtEnd = table.Column<int>(type: "int", nullable: false),
                    OpenBusKey = table.Column<int>(type: "int", nullable: true, computedColumnSql: "CASE WHEN `State` IN (1, 2) THEN `BusId` ELSE NULL END", stored: true),
                    OpenDriverKey = table.Column<int>(type: "int", nullable: true, computedColumnSql: "CASE WHEN `State` IN (1, 2) THEN `DriverId` ELSE NULL END", stored: true),
                    Version = table.Column<uint>(type: "int unsigned", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusTrips", x => x.BusTripId);
                    table.ForeignKey(
                        name: "FK_BusTrips_Buses_BusId",
                        column: x => x.BusId,
                        principalTable: "Buses",
                        principalColumn: "BusId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BusTrips_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalTable: "Drivers",
                        principalColumn: "DriverId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BusTrips_Routes_RouteId",
                        column: x => x.RouteId,
                        principalTable: "Routes",
                        principalColumn: "RouteId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DriverActivationCodes",
                columns: table => new
                {
                    DriverActivationCodeId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    DriverId = table.Column<int>(type: "int", nullable: false),
                    CodeHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UsedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    SupersededAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedByAdminId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverActivationCodes", x => x.DriverActivationCodeId);
                    table.ForeignKey(
                        name: "FK_DriverActivationCodes_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalTable: "Drivers",
                        principalColumn: "DriverId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DriverDevices",
                columns: table => new
                {
                    DriverDeviceId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    DriverId = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Label = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverDevices", x => x.DriverDeviceId);
                    table.ForeignKey(
                        name: "FK_DriverDevices_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalTable: "Drivers",
                        principalColumn: "DriverId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TripDiscrepancies",
                columns: table => new
                {
                    TripDiscrepancyId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    BusTripId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ResolvedByAdminId = table.Column<int>(type: "int", nullable: true),
                    Resolution = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripDiscrepancies", x => x.TripDiscrepancyId);
                    table.ForeignKey(
                        name: "FK_TripDiscrepancies_BusTrips_BusTripId",
                        column: x => x.BusTripId,
                        principalTable: "BusTrips",
                        principalColumn: "BusTripId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripDiscrepancies_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "StudentId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TripHandovers",
                columns: table => new
                {
                    TripHandoverId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    BusTripId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: true),
                    RfidCardId = table.Column<int>(type: "int", nullable: true),
                    MaskedCardUid = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RouteStopId = table.Column<int>(type: "int", nullable: true),
                    EventType = table.Column<int>(type: "int", nullable: true),
                    RequiresGuardianFace = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    RejectCode = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RejectMessage = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    GuardianId = table.Column<int>(type: "int", nullable: true),
                    MatchScore = table.Column<double>(type: "double", nullable: true),
                    LivenessResult = table.Column<int>(type: "int", nullable: true),
                    VerificationSessionId = table.Column<int>(type: "int", nullable: true),
                    FaceAttempts = table.Column<int>(type: "int", nullable: false),
                    JourneyEventId = table.Column<int>(type: "int", nullable: true),
                    ScanId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ClientRecordedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    SubmittedOffline = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<uint>(type: "int unsigned", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripHandovers", x => x.TripHandoverId);
                    table.ForeignKey(
                        name: "FK_TripHandovers_BusTrips_BusTripId",
                        column: x => x.BusTripId,
                        principalTable: "BusTrips",
                        principalColumn: "BusTripId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripHandovers_Guardians_GuardianId",
                        column: x => x.GuardianId,
                        principalTable: "Guardians",
                        principalColumn: "GuardianId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripHandovers_JourneyEvents_JourneyEventId",
                        column: x => x.JourneyEventId,
                        principalTable: "JourneyEvents",
                        principalColumn: "JourneyEventId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripHandovers_RfidCards_RfidCardId",
                        column: x => x.RfidCardId,
                        principalTable: "RfidCards",
                        principalColumn: "RfidCardId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripHandovers_RouteStops_RouteStopId",
                        column: x => x.RouteStopId,
                        principalTable: "RouteStops",
                        principalColumn: "RouteStopId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripHandovers_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "StudentId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationSessions_DriverId",
                table: "VerificationSessions",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_JourneyEvents_BusTripId",
                table: "JourneyEvents",
                column: "BusTripId");

            migrationBuilder.CreateIndex(
                name: "IX_BusTrips_BusId",
                table: "BusTrips",
                column: "BusId");

            migrationBuilder.CreateIndex(
                name: "IX_BusTrips_DriverId_StartedAt",
                table: "BusTrips",
                columns: new[] { "DriverId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BusTrips_OpenBusKey",
                table: "BusTrips",
                column: "OpenBusKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusTrips_OpenDriverKey",
                table: "BusTrips",
                column: "OpenDriverKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusTrips_RouteId",
                table: "BusTrips",
                column: "RouteId");

            migrationBuilder.CreateIndex(
                name: "IX_BusTrips_ServiceDate_BusId",
                table: "BusTrips",
                columns: new[] { "ServiceDate", "BusId" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivationCodes_CodeHash",
                table: "DriverActivationCodes",
                column: "CodeHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivationCodes_DriverId",
                table: "DriverActivationCodes",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverDevices_DriverId",
                table: "DriverDevices",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverDevices_TokenHash",
                table: "DriverDevices",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripDiscrepancies_BusTripId_StudentId_Kind",
                table: "TripDiscrepancies",
                columns: new[] { "BusTripId", "StudentId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripDiscrepancies_ResolvedAt",
                table: "TripDiscrepancies",
                column: "ResolvedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TripDiscrepancies_StudentId",
                table: "TripDiscrepancies",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_BusTripId_ScanId",
                table: "TripHandovers",
                columns: new[] { "BusTripId", "ScanId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_BusTripId_State",
                table: "TripHandovers",
                columns: new[] { "BusTripId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_GuardianId",
                table: "TripHandovers",
                column: "GuardianId");

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_JourneyEventId",
                table: "TripHandovers",
                column: "JourneyEventId");

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_RfidCardId",
                table: "TripHandovers",
                column: "RfidCardId");

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_RouteStopId",
                table: "TripHandovers",
                column: "RouteStopId");

            migrationBuilder.CreateIndex(
                name: "IX_TripHandovers_StudentId_ReceivedAt",
                table: "TripHandovers",
                columns: new[] { "StudentId", "ReceivedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_JourneyEvents_BusTrips_BusTripId",
                table: "JourneyEvents",
                column: "BusTripId",
                principalTable: "BusTrips",
                principalColumn: "BusTripId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JourneyEvents_BusTrips_BusTripId",
                table: "JourneyEvents");

            migrationBuilder.DropTable(
                name: "DriverActivationCodes");

            migrationBuilder.DropTable(
                name: "DriverDevices");

            migrationBuilder.DropTable(
                name: "TripDiscrepancies");

            migrationBuilder.DropTable(
                name: "TripHandovers");

            migrationBuilder.DropTable(
                name: "BusTrips");

            migrationBuilder.DropIndex(
                name: "IX_VerificationSessions_DriverId",
                table: "VerificationSessions");

            migrationBuilder.DropIndex(
                name: "IX_JourneyEvents_BusTripId",
                table: "JourneyEvents");

            migrationBuilder.DropColumn(
                name: "DriverId",
                table: "VerificationSessions");

            migrationBuilder.DropColumn(
                name: "TripHandoverId",
                table: "VerificationSessions");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "BusTripId",
                table: "JourneyEvents");

            migrationBuilder.DropColumn(
                name: "FailedLoginCount",
                table: "Drivers");

            migrationBuilder.DropColumn(
                name: "LockedUntil",
                table: "Drivers");

            migrationBuilder.DropColumn(
                name: "LoginEnabled",
                table: "Drivers");

            migrationBuilder.DropColumn(
                name: "PasswordHash",
                table: "Drivers");

            migrationBuilder.AlterColumn<int>(
                name: "CreatedByAdminId",
                table: "VerificationSessions",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
