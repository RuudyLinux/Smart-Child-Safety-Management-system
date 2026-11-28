# Bus dual verification — core workflow Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (owner forbids subagents). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Driver role, bus trips, RFID + live guardian face handovers with the school-stop RFID-only exception, and a separate Flutter driver app — working end to end.

**Architecture:** New Application services (`DriverAuthService`, `TripService`, `TripHandoverService`) on top of existing repositories; face checks reuse `VerificationSessionService` through an owner abstraction; journey writes stay inside `IJourneyRepository.RunSerializedForStudentAsync`. New `/api/driver/*` controllers with a `DriverOnly` policy.

**Tech Stack:** .NET 10, EF Core 9 (Pomelo MySQL + Npgsql), xUnit, Flutter 3 (`flutter_secure_storage`, `camera`, `nfc_manager`, `provider`, `http`).

**Spec:** `docs/superpowers/specs/2026-11-28-bus-dual-verification-design.md`

## Global Constraints

- Instants UTC; `ServiceDate` and day boundaries only via `SchoolClock`; school days only via `ISchoolScheduleProvider`.
- Journey writes only inside `RunSerializedForStudentAsync`; transitions only via `JourneyValidationService`.
- History FKs RESTRICT; no hard deletes; DTO changes additive; existing migrations untouched.
- Both providers: `has-pending-model-changes` clean for MySQL and PostgreSQL after model edits.
- `Transport:RequireDriverVerification` default `true`.
- Driver face sessions: liveness always required; no gallery path; no `GuardianVerification` row.
- No subagents.

## Review Focus

- Card revoked/unassigned between scan and face pass → final commit must refuse (`TripHandoverServiceTests.FinalCommit_RefusesWhenCardRevokedMeanwhile`).
- Trip paused/ended while a handover awaits face → live pass refused (`..._RefusesWhenTripPaused`).
- Student moved to another bus mid-trip → scan and commit refused (`Scan_RejectsWrongBus`).
- Same `ScanId` resent (offline retry) → original handover returned, no duplicate event (`Scan_SameScanIdReturnsOriginal`).
- Guardian linked but `IsAuthorizedForPickup=false` or archived → face pass is `Unauthorised` (`Face_UnauthorisedGuardianRejected`).

---

### Task 1: Domain + persistence + migrations
**Files:** Domain `Enums.cs` (+`RouteStopKind`, `TripDirection`, `TripState`, `HandoverState`, `TripDiscrepancyKind`, `EventSource.DriverApp=3`, `AppRole.Driver=3`); new entities `BusTrip`, `TripHandover`, `TripDiscrepancy`, `DriverDevice`, `DriverActivationCode`; modify `RouteStop` (+`Kind`), `Driver` (+login fields), `VerificationSession` (`CreatedByAdminId` nullable, +`DriverId`, `TripHandoverId`), `JourneyEvent` (+`TripId`). Config `TripConfiguration.cs`; Postgres computed-key SQL in `ApplyPostgresMappings`. Migrations `DriverTrips` in both projects.
- [ ] Build; add both migrations; both `has-pending-model-changes` report none; review generated SQL is additive (only `ALTER ... NULL` on `CreatedByAdminId`).

### Task 2: Driver authentication
**Interfaces produced:** `IDriverAuthService.ActivateAsync(DriverActivateRequest) -> Result<DriverAuthResultDto>`, `LoginAsync(DriverLoginRequest)`, `ChangePasswordAsync(driverId, ...)`, admin `SetLoginEnabledAsync`, `IssueActivationCodeAsync -> Result<string>`, `ListDevicesAsync`, `RevokeDeviceAsync`; `IJwtTokenGenerator.GenerateToken(..., IDictionary<string,string>? extraClaims)` (optional, additive) with claim `did`.
- [ ] Unit tests (`DriverAuthServiceTests`): activation single use + expiry; wrong device secret refused; lockout after 5 failures for 15 min; disabled login refused.
- [ ] Implement; `OnTokenValidated` Driver branch checks driver Active, `LoginEnabled`, device not revoked; `DriverOnly` policy.

### Task 3: Trips
**Interfaces:** `ITripService.StartAsync(driverId, TripDirection)`, `PauseAsync`, `ResumeAsync`, `EndAsync(driverId, tripId) -> Result<TripDto>`, `GetDriverHomeAsync(driverId) -> Result<DriverHomeDto>`.
- [ ] Tests (`TripServiceTests`): start refused when not bus's driver / bus inactive / no route / non-school day / open trip exists; pause→resume; end creates `TripDiscrepancy` per onboard student and records no exit.

### Task 4: Handovers (RFID + face + school exception)
**Interfaces:** `ITripHandoverService.ScanAsync(driverId, tripId, TripScanRequest) -> Result<TripHandoverDto>`, `IssueChallengeAsync(driverId, handoverId)`, `LiveVerifyAsync(driverId, handoverId, LiveVerifyRequest)`; `VerificationSessionService` gains `StartForDriverAsync`, owner-aware `IssueChallengeAsync/LiveVerifyAsync` overloads (admin signatures unchanged).
- [ ] Tests (`TripHandoverServiceTests`): every row of the design §4 derivation table; invalid/inactive/lost/unassigned card; wrong bus; wrong/missing/inactive stop; stop not on route; paused trip; duplicate (journey says already recorded); same ScanId; face pass commits `BusBoarding` with `TripId` + guardian; unauthorised guardian; liveness fail; attempts exhausted → Rejected; Review Focus cases.

### Task 5: Legacy scan guard
- [ ] Test: `/api/rfid/scan` with `BusBoarding` refused when `RequireDriverVerification` true, audit entry written; `SchoolArrival` unchanged. Implement in `RfidService.ProcessScanAsync` before the lock.

### Task 6: API + Admin
- [ ] Controllers `DriverAuthController`, `DriverController`; admin endpoints for driver login/devices/codes, stop kind, `stop-issues`, trips list/detail/resolve discrepancy. AdminWeb: Transportation driver page (login + devices + code), route page (stop kind), new "Stop issues" + "Trips" pages.
- [ ] Integration tests (`DriverTripApiTests`) covering login → start → school-stop scan → face (fake face service) → event, and authorization matrix (guardian/admin token on driver endpoints → 403; other driver's trip → 404).

### Task 7: Driver app (`apps/driver_app`)
- [ ] Scaffold, login/activation, dashboard, trip controls, verify screen (RFID stage → face stage with challenge burst → server result), NFC + debug-only mock reader; `flutter analyze` + widget/unit tests for state machine and api client.

### Later phases (own design notes): GPS + background location, parent live tracking + notifications, fleet admin, offline queue, reports, docs.
