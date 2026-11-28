# Bus trips, driver app and dual verification — design

Status: approved by the project owner on 2026-11-28 (chat). Business-rule changes listed in §2 are explicitly approved.

## 1. Intent

Children ride the school bus. Today a bus checkpoint (`BusBoarding`, `BusDropoff`) is recorded by an RFID tap alone,
so nobody checks *who* hands the child over at home. The new workflow makes the driver, using a dedicated phone app,
prove two things at every home stop: the child (RFID card) and the adult handing over or receiving the child (live
guardian face through the existing ArcFace pipeline). When both pass, the server authorises automatically — no admin.
School-end stops need RFID only, because no guardian is present there.

Goals: server-enforced dual verification at home stops; trip lifecycle owned by an authenticated, device-bound driver;
a separate Flutter driver app; later phases GPS, parent live tracking, fleet admin, offline sync, reports.

Non-goals: student face recognition, QR codes, admin approval of routine boarding/exit, replacing ArcFace, changing the
admin-desk pickup flow (it keeps mandatory admin approval).

Anti-goals (failure even if it "works"): any path that records a home-stop bus event without a live, authorised
guardian face; a client-chosen event type or stop kind; a success shown before the server committed; offline face
authorisation; weakening liveness / token / replay / threshold settings.

## 2. Approved rule changes

1. `Transport:RequireDriverVerification` (default `true`, fail-closed). When true, `POST /api/rfid/scan` (admin or
   scanner device) refuses `BusBoarding` and `BusDropoff`, logs the refusal in the audit trail, and returns a clear
   reason. `SchoolArrival` / `SchoolDeparture` gate scans are unchanged. Device keys and `ScanId` idempotency unchanged.
2. Strict stops: home pickup must be at the student's `PickupStopId`, home drop-off at `DropStopId`; the stop must be
   active and on the trip's route. Missing/inactive stops are rejected with a reason, and the Admin portal lists
   students with missing or invalid stop assignments.
3. Offline: only RFID-only school-stop scans may be queued offline. Home pickup / drop-off are never authorised offline.

## 3. Data model (additive; MySQL reference + PostgreSQL mappings; new migrations only)

- `RouteStop.Kind` (`RouteStopKind`: Regular=1, School=2; default Regular). Only `School` stops allow RFID-only events.
  `Latitude`/`Longitude` (nullable decimal) added in the GPS phase.
- `Driver` login fields: `PasswordHash?`, `LoginEnabled`, `PasswordResetRequired`, `FailedLoginCount`,
  `LockedUntil?`. Login identifier = `EmployeeCode` (already unique).
- `DriverDevice`: `DriverId`, `TokenHash` (SHA-256 of a 256-bit device secret held by the phone), `Label`,
  `CreatedAt`, `LastUsedAt`, `RevokedAt?`. Never deleted.
- `DriverActivationCode`: `DriverId`, `CodeHash`, `ExpiresAt`, `UsedAt?`, `CreatedByAdminId`. Single use, 24 h.
- `BusTrip`: `BusId`, `RouteId`, `DriverId`, `Direction` (ToSchool=1, FromSchool=2), `ServiceDate` (school date via
  `SchoolClock`), `State` (Active=1, Paused=2, Completed=3), `StartedAt`, `PausedAt?`, `EndedAt?`,
  `OnboardAtEnd` (count flagged), `Version`. Computed `OpenBusKey` / `OpenDriverKey` (= id while Active/Paused, else
  null) with unique indexes: one open trip per bus and per driver, enforced by the database.
- `TripHandover`: one row per scan attempt. `TripId`, `StudentId?`, `RfidCardId?`, `MaskedCardUid`, `StopId?`,
  `EventType?` (derived), `RequiresFace`, `State` (AwaitingFace=1, Authorized=2, Rejected=3, Expired=4),
  `RejectReason` (code) + `RejectMessage`, `GuardianId?`, `MatchScore?`, `LivenessResult?`, `SessionId?`,
  `JourneyEventId?`, `ScanId` (client idempotency key, unique per trip), `ClientRecordedAt?`, `ReceivedAt`,
  `DecidedAt?`, `ExpiresAt?`, `Offline` flag, `Version`.
- `VerificationSession`: `CreatedByAdminId` becomes nullable; add `DriverId?`, `TripHandoverId?`.
  Exactly one owner is set.
- `JourneyEvent.TripId?` (FK, RESTRICT) and new `EventSource.DriverApp = 3` (additive enum value).
- `TripDiscrepancy` (phase 1 minimal): `TripId`, `StudentId`, `Kind` (OnboardAtTripEnd), `CreatedAt`, `ResolvedAt?`,
  `ResolvedByAdminId?`, `Resolution?`.

History tables use RESTRICT FKs; nothing is hard-deleted.

## 4. State machines

Trip: `(none) -Start-> Active <-Pause/Resume-> Paused`; `Active|Paused -End-> Completed`.
Start requires: driver active + login enabled, bus active, `Bus.DriverId == driver`, bus has an active route, school
day per `ISchoolScheduleProvider`, no open trip for the bus or the driver. Paused: all scans refused. End: always
allowed; every student whose last event on this trip leaves them on the bus (`BusBoarding` without `SchoolArrival`, or
`SchoolDeparture` without `BusDropoff`) gets a `TripDiscrepancy`; nobody is auto-exited.

Journey: existing `JourneyValidationService` chain, unchanged.

Event derivation (server only):

| Direction | Stop kind | Event | Face | Extra checks |
|---|---|---|---|---|
| ToSchool | Regular | BusBoarding | required | stop == `PickupStopId` |
| ToSchool | School | SchoolArrival (+attendance) | no | boarded on this trip |
| FromSchool | School | SchoolDeparture (+attendance) | no | journey: last event SchoolArrival |
| FromSchool | Regular | BusDropoff | required | stop == `DropStopId`, SchoolDeparture on this trip |

Always: card exists, `Active`, assigned; student active; student's active `StudentBusAssignment.BusId == trip.BusId`;
stop active and on `trip.RouteId`; trip Active and owned by the caller.

Handover: RFID fail → `Rejected`. School stop → event committed → `Authorized`. Home stop → `AwaitingFace` with a
driver-owned `VerificationSession` (lifetime = `FaceVerification:SessionLifetime`); live pass → final commit →
`Authorized`; attempts exhausted → `Rejected`; lifetime passed → `Expired`. A second scan of the same card on the same
trip while `AwaitingFace` returns the open handover. Final commit runs inside `RunSerializedForStudentAsync`, re-checks
trip/card/assignment/journey, writes the `JourneyEvent` (+attendance for school events) and the handover in one save.
Notifications are sent after the commit, only for committed events.

## 5. Face verification reuse

`VerificationSessionService` gains an owner abstraction (`Admin(id)` or `Driver(id)`). Admin behaviour is unchanged.
Driver sessions: no identify/gallery endpoint; challenge + live-verify only; liveness always required regardless of
`Verification:RequireLiveness`; candidates are the student's linked guardians and authorisation is
`IsAuthorizedForPickup && Guardian.Status == Active` (existing `Authorise`). A driver live pass does **not** create a
`GuardianVerification` (that table is the admin-desk queue); the handover stores the outcome. Same thresholds, token
hashing, single use, expiry, max attempts, neutral-frame replay hash, face audit log (actor role `Driver`).

## 6. Driver authentication

Admin enables login for a driver and issues an activation code (shown once). The app activates with
`EmployeeCode + code + new password` and receives a device secret (stored in secure storage; server keeps the hash).
Sign-in: `EmployeeCode + password + device secret` → JWT (role `Driver`, `sub` = driverId, `did` = device id).
`OnTokenValidated` rejects the token unless the driver is active, login enabled, and the device is not revoked.
Admin can revoke devices, disable login, or issue a new code (revokes nothing else). Lockout after 5 failed passwords
for 15 minutes. Rate limited by the existing `Auth` policy.

## 7. API (all new under `/api/driver`, policy `DriverOnly`)

- `POST auth/activate`, `POST auth/login`, `POST auth/change-password`
- `GET me` (driver, bus, route, ordered stops with kind, roster with stops and today's state, open trip)
- `POST trips` {direction}, `POST trips/{id}/pause|resume|end`, `GET trips/{id}`, `GET trips/{id}/handovers`
- `POST trips/{id}/scans` {cardUid, stopId, scanId, clientRecordedAt?, offline?}
- `POST handovers/{id}/challenge`, `POST handovers/{id}/live-verify` {challengeToken, frames}
- Admin: `POST /api/transportation/drivers/{id}/login` (enable/disable), `.../activation-code`, `GET .../devices`,
  `POST .../devices/{deviceId}/revoke`, `PATCH` route stop kind, `GET /api/transportation/stop-issues`,
  `GET /api/trips` (+ handovers, discrepancies, resolve).
- Guardian: `GET /api/guardian/me/students/{id}/trips/today` (additive).

## 8. Driver app (`apps/driver_app/`)

Flutter, separate bundle id `in.childguard.driver`. Layers: `core` (api client, secure storage, theme),
`data` (repositories), `rfid` (abstraction `RfidReader` with `NfcRfidReader` (Android/iOS NFC, ISO 14443 UID) and a
`MockRfidReader` only in debug builds, clearly labelled), `features` (auth, dashboard, trip, verify, emergency later).
The verify screen shows `STUDENT RFID → GUARDIAN FACE → AUTOMATIC AUTHORIZATION` and shows success only from a server
`Authorized` response. Light theme.

## 9. Left to the builder

Exact DTO field names, UI copy, index names, test fakes. Later phases (GPS, parent live map, fleet, offline queue,
reports) get their own short design notes in this folder before implementation.
