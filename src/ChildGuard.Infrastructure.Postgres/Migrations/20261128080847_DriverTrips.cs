using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ChildGuard.Infrastructure.Postgres.Migrations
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
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<int>(
                name: "DriverId",
                table: "VerificationSessions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TripHandoverId",
                table: "VerificationSessions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "RouteStops",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "BusTripId",
                table: "JourneyEvents",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailedLoginCount",
                table: "Drivers",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntil",
                table: "Drivers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LoginEnabled",
                table: "Drivers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PasswordHash",
                table: "Drivers",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BusTrips",
                columns: table => new
                {
                    BusTripId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BusId = table.Column<int>(type: "integer", nullable: false),
                    RouteId = table.Column<int>(type: "integer", nullable: false),
                    DriverId = table.Column<int>(type: "integer", nullable: false),
                    Direction = table.Column<int>(type: "integer", nullable: false),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PausedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OnboardAtEnd = table.Column<int>(type: "integer", nullable: false),
                    OpenBusKey = table.Column<int>(type: "integer", nullable: true, computedColumnSql: "CASE WHEN \"State\" IN (1, 2) THEN \"BusId\" ELSE NULL END", stored: true),
                    OpenDriverKey = table.Column<int>(type: "integer", nullable: true, computedColumnSql: "CASE WHEN \"State\" IN (1, 2) THEN \"DriverId\" ELSE NULL END", stored: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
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
                });

            migrationBuilder.CreateTable(
                name: "DriverActivationCodes",
                columns: table => new
                {
                    DriverActivationCodeId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DriverId = table.Column<int>(type: "integer", nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SupersededAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedByAdminId = table.Column<int>(type: "integer", nullable: false)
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
                });

            migrationBuilder.CreateTable(
                name: "DriverDevices",
                columns: table => new
                {
                    DriverDeviceId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DriverId = table.Column<int>(type: "integer", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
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
                });

            migrationBuilder.CreateTable(
                name: "TripDiscrepancies",
                columns: table => new
                {
                    TripDiscrepancyId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BusTripId = table.Column<int>(type: "integer", nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvedByAdminId = table.Column<int>(type: "integer", nullable: true),
                    Resolution = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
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
                });

            migrationBuilder.CreateTable(
                name: "TripHandovers",
                columns: table => new
                {
                    TripHandoverId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BusTripId = table.Column<int>(type: "integer", nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: true),
                    RfidCardId = table.Column<int>(type: "integer", nullable: true),
                    MaskedCardUid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RouteStopId = table.Column<int>(type: "integer", nullable: true),
                    EventType = table.Column<int>(type: "integer", nullable: true),
                    RequiresGuardianFace = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    RejectCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RejectMessage = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    GuardianId = table.Column<int>(type: "integer", nullable: true),
                    MatchScore = table.Column<double>(type: "double precision", nullable: true),
                    LivenessResult = table.Column<int>(type: "integer", nullable: true),
                    VerificationSessionId = table.Column<int>(type: "integer", nullable: true),
                    FaceAttempts = table.Column<int>(type: "integer", nullable: false),
                    JourneyEventId = table.Column<int>(type: "integer", nullable: true),
                    ScanId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ClientRecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SubmittedOffline = table.Column<bool>(type: "boolean", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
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
                });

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
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
