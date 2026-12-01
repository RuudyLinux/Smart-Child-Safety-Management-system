# Bus trips and the ChildGuard Driver app

This guide covers the bus handover workflow, the separate Flutter driver app (`apps/driver_app`), the RFID hardware it
supports, how it uses the existing ArcFace guardian verification, configuration, builds, and what is not built yet.

## 1. The rule

A student gets on or off the bus at a home stop only when **both** checks pass on the server:

1. **Student:** the RFID card is registered, `Active`, assigned to an active student, and that student's active bus
   assignment is this bus.
2. **Guardian:** a live face (head-turn challenge, passive anti-spoofing, replay block) matches a guardian who is
   active and `IsAuthorizedForPickup` **for this student**.

When both pass, the checkpoint is recorded automatically. No admin approves it. Configured **school stops** need the
card only, because no guardian is there.

| Trip direction | Stop kind | Checkpoint recorded | Guardian face | Also required |
|---|---|---|---|---|
| ToSchool (morning) | Regular (home) | Bus boarding | required | the stop is the student's `PickupStopId` |
| ToSchool | School | School arrival (+ attendance) | not required | the student boarded on this trip |
| FromSchool (afternoon) | School | School departure (+ attendance) | not required | the student is at school (journey state) |
| FromSchool | Regular (home) | Bus drop-off | required | the stop is the student's `DropStopId`, and the student boarded at school on this trip |

The server works out the checkpoint from the trip and the stop. The app never sends it. Every check is repeated
under the student's journey lock, with fresh database reads, just before the checkpoint is written. So a card
revoked, a trip paused or a student moved to another bus while the guardian is at the camera still blocks the
handover. Guardians are notified only after the checkpoint is committed.

The desk pickup flow (admin web, Verification page) is unchanged and still needs an administrator's approval.

### Refusal codes (`TripHandoverDto.rejectCode`)

`TRIP_NOT_ACTIVE`, `STOP_INVALID`, `CARD_UNKNOWN`, `CARD_REVOKED`, `CARD_UNASSIGNED`, `STUDENT_INACTIVE`, `WRONG_BUS`,
`STOP_NOT_ASSIGNED`, `WRONG_STOP`, `NOT_ON_BUS`, `JOURNEY_STATE`, `ALREADY_RECORDED`, `OFFLINE_NOT_ALLOWED`,
`CLOCK_INVALID`, `NO_GUARDIAN_FACE`, `FACE_FAILED`, `EXPIRED`. Each one comes with a plain-language `message`.

### Fixed scanners

`Transport:RequireDriverVerification` is `true` by default (fail-closed). With it on, `POST /api/rfid/scan` refuses
`BusBoarding` and `BusDropoff` with a clear message and writes an `RfidBusScanBlocked` audit entry. School-gate
`SchoolArrival` and `SchoolDeparture` scans work as before, and device keys and `ScanId` idempotency are unchanged.
Set it to `false` only if the school does not use the driver app at all.

## 2. Trips

`(none) → Active ⇄ Paused → Completed`. Only the bus's assigned driver can start a trip, and only on a school day
(`ISchoolScheduleProvider`). The route must have an active school stop. Each bus and each driver can have only one
open (Active or Paused) trip, and unique database keys enforce this too. A paused trip refuses every scan.

Ending a trip never records anyone as having left the bus. A student whose last checkpoint on the trip leaves them
on board becomes a `TripDiscrepancy`. The school office resolves it on **Bus Trips** with a written reason, and the
resolution is audited. It does not invent a checkpoint.

## 3. Driver sign-in (device-bound)

1. Admin web → Transportation → the driver → **Driver app** → *Issue activation code*. The code is single use, valid
   24 h, shown once, and only its SHA-256 is stored. The driver needs an employee ID, which is their sign-in name.
2. On the phone: *Activate* with employee ID, the code and a new password. The server returns a 256-bit device
   secret once. The phone keeps it in the Keychain / Android Keystore, and the server stores only its hash.
3. Later sign-ins need the employee ID, the password **and** that device secret. After 5 wrong attempts the account
   locks for 15 minutes.
4. Every request re-checks the token: the driver must be active, sign-in enabled, and the device (`did` claim) not
   revoked. Revoking a phone or disabling sign-in ends access at once.

Forgotten password: the office issues a new activation code, and activating again sets a new password.

## 4. Guardian face (existing ArcFace pipeline)

The driver path reuses `VerificationSessionService` through a driver-owned `VerificationSession` (`DriverId` and
`TripHandoverId` are set, `CreatedByAdminId` is null). It keeps the same quality, detection, identity (ArcFace via
`face-service`), authorisation and liveness layers, and the same thresholds. It also keeps the hashed single-use
challenge tokens, the expiry, the attempt limit, the neutral-frame replay hash and the face audit log (actor `Driver`).
There are three differences, all stricter:

- There is no identify or gallery step: only the live burst.
- A live-person check is always required, whatever `Verification:RequireLiveness` says.
- A pass creates no `GuardianVerification` (that table is the desk's approval queue). The `TripHandover` records the
  guardian, score and liveness result instead.

Recommendation: set `FaceVerification:RequireHeadTurn=true` in production. It is currently `false` in
`appsettings.json`, so challenges are "look straight" with passive anti-spoofing only. The setting is shared with the
desk, so changing it is a school decision.

No image is stored. Frames go from the phone camera straight to the API and on to the face service.

Guardian face photos (and guardian profile photos) are added only by the school office in admin web (Guardians → the
guardian). The guardian app cannot register, add or remove them, and the guardian's own routes
(`POST`/`DELETE /api/me/photo`, `POST /api/me/face-registration`, `POST /api/me/face-references[/analyze]`,
`DELETE /api/me/face-references/{id}`) answer 403: "Photos and face photos are managed by the school office. Please
ask the school office to update them." A guardian with no registered face therefore cannot pass a bus-door or desk
face check until they visit the office.

## 5. RFID hardware

| Reader | Frequency / protocol | Cards | Status in the app |
|---|---|---|---|
| Phone NFC (Android, iPhone XS or later) | 13.56 MHz, ISO 14443 A/B, ISO 15693 | MIFARE Classic / Ultralight / DESFire, NTAG 21x, ISO 15693 tags | **Implemented** (`NfcRfidReader`) |
| Bluetooth reader (BLE / SPP) | either band, depending on the reader | 125 kHz EM4100 / HID Prox, or 13.56 MHz | integration point: implement `RfidReader` with the vendor SDK |
| **USB reader (keyboard / HID mode)** with OTG adapter | 125 kHz or 13.56 MHz, depending on the reader | whatever the reader supports | **Implemented** (`UsbWedgeRfidReader`), the app's default |
| Development reader | none: UID typed by hand | — | **Debug builds only.** Labelled on screen, never in release |

- **USB readers (this school's choice):** plug the reader into the phone with an OTG (USB-C or Lightning) adapter. It
  must be in **keyboard (HID wedge) mode**: it types the card number, normally followed by Enter. Open *Verify
  student*, press *Scan student card*, tap the card. No driver or permission is needed. The number is sent exactly as
  typed, so use the **same reader model and output format** (for example 10-digit decimal) at the school desk when
  registering cards, or the bus will report "This card is not registered". Serial-only (non-HID) readers are not
  supported.
- Phones cannot read **125 kHz** proximity cards. A school with EM4100 or HID Prox cards needs an external reader.
- A card UID is an identifier, not proof: plain UIDs can be cloned. This is one reason a home handover also needs the
  guardian's face. For new cards use **MIFARE DESFire EV2/EV3** with mutual authentication. Doing that needs the
  vendor key-management SDK and a reader adapter that authenticates before returning the UID (integration point:
  `RfidReader.readOnce`).
- UIDs are sent as upper-case hex without separators, which is the format the RFID inventory stores.
- Duplicate taps: each tap carries a `scanId`, and a resend returns the original result. A second tap while the
  guardian step is open returns that same step. A tap after the checkpoint is recorded is refused as
  `ALREADY_RECORDED`.

## 5a. GPS tracking

While a trip is open (Active or Paused), the app records the phone's real GPS, including with the screen off:

- **Android:** a foreground service with the notification "Trip in progress — sharing bus location".
- **iOS:** the Location background mode, which needs the "Always" permission.

Tracking starts and stops with the server's open trip, so it resumes when the app is reopened. Sampling keeps one
fix every 10 s or every 25 m, whichever comes first. Fixes keep the phone's own timestamps, wait in memory and are
sent every 30 s (and before the trip ends) in batches of up to 100. A failed upload keeps them for the next try.

`POST /api/driver/trips/{id}/locations` accepts fixes only for the driver's own open trip. The server judges each fix:

| Check | Result |
|---|---|
| lat/lon out of range, (0, 0), recorded in the future (+2 min) or before the trip started | refused (index + reason in the response) |
| accuracy worse than 100 m | stored as `LowAccuracy` |
| implied speed over 150 km/h from the last good fix, or a mock-location provider (Android) | stored as `Suspicious` |
| same trip and same device time again | duplicate, not stored twice |

Only `Ok` fixes are the bus's position. The trip's GPS status is one of:

- `Live`
- `Stale`: no good fix for 120 s
- `NoData`
- `Ended`

The admin Bus Trips pages show the status, the last fix with an OpenStreetMap link, and the suspicious and
low-accuracy counts (`GET /api/transport-ops/trips/{id}/location`). The driver dashboard shows Live, Finding
position, No recent position, Not reaching the server, Permission needed or Location off, with *Open settings* and
*Try again*.

Route stops have optional latitude and longitude (admin web → route → stop), used in the next phase for arrival
estimates. All thresholds are in the `Location` configuration section. The phone never simulates a position.

## 5b. Parent live tracking (guardian app)

Guardian app → child → Transport → **Live bus** (`GET /api/me/students/{id}/bus-live`, guardian of that child only;
anyone else gets 403). The screen shows:

- the child's bus, registration, driver, route and stops (the child's pickup and drop-off stops highlighted)
- the current or latest trip today
- **only while that trip is open:** the bus position on an OpenStreetMap map, the GPS status and the time of the last
  position

Nothing about other students is shown. The screen refreshes every 15 s.

**Arrival estimate:** shown only when GPS is Live, the child's stop has coordinates, and at least 2 good fixes exist in
the last 5 minutes. It uses straight-line distance × 1.3 over the recent average speed, clamped to 10–50 km/h, and is
labelled as an estimate. In the morning it targets the pickup stop until the child boards; in the afternoon, the
drop-off stop while the child is on the bus. Otherwise the screen says why there is no estimate.

**Notifications** (type `Transport`, in-app and push, only from data the server stored):

| Notification | When | Who |
|---|---|---|
| trip started / ended | the driver starts or ends the trip | every guardian of a student assigned to the bus (once each) |
| bus approaching | the bus's latest good fix is within 500 m of the child's target stop | that child's guardians, once per trip and stop |
| GPS interrupted | an open trip has no good fix for 120 s (or none since it started), checked every 60 s | every guardian on the bus, once per interruption |

The `TripAlerts` table keeps each alert to a single send. Settings live in the `ParentTracking` section; set
`MonitorSeconds: 0` to switch off the GPS check.

**Map tiles:** the default is `https://tile.openstreetmap.org/{z}/{x}/{y}.png` with the attribution "© OpenStreetMap
contributors". The public servers have a fair-use policy that does not allow heavy app traffic. For production, point
the app at the school's own tile server or a commercial OSM provider with
`--dart-define=MAP_TILE_URL=https://.../{z}/{x}/{y}.png`.

## 5c. Emergency / SOS

Driver app → dashboard → **Emergency / SOS**. The screen starts with "If anyone is in danger, call 112 now" and a
*Call 112* button that opens the phone dialer. The driver then chooses one of:

- Medical
- Accident
- Vehicle breakdown
- Student safety
- Security
- Other (a description is required)

The driver can add details and confirms before anything is sent.

`POST /api/driver/emergencies` stores the report first. It records the type, description, driver, bus, the open trip
if there is one, and the position: the phone's own fix if it is under 2 minutes old or can be taken within 8 s,
otherwise the trip's last good GPS fix (labelled as such). The phone's `clientReportId` makes a resend return the
same report. After storing it, the server:

- emails every active administrator immediately, with driver and phone, bus, trip, position as an OpenStreetMap link,
  and the description; sent and failed counts are kept on the report
- sends a calm Transport notification to guardians of students the records show **on the bus**: "…the school has
  been alerted and will contact you". The driver's description is never sent to parents.

On the phone, an unsent report shows **NOT SENT YET**. It is retried every 10 s with the same id until the server
confirms, and the app only says *Sent* after that. It then polls the status (Acknowledged / Resolved).

Admin web:

- A red banner on every page while any emergency is unacknowledged (polled every 20 s).
- **Bus Trips → Emergencies**: driver phone (tap to call), bus, trip, position, description, alert counts;
  *Acknowledge* records who and when; *Resolve* needs a written note. Every step is audited.

Admin email needs a configured email provider (`Email` section); without one, emails are logged and counted as sent
by the logging sender.

## 5d. Live fleet (admin web)

**Bus Trips → Live fleet** (`/BusTrips/Fleet`, API `GET /api/transport-ops/fleet`, admins only) refreshes every 15 s.

- **Counters:**
  - trips running (and paused)
  - students on board
  - GPS live
  - GPS stale or missing
  - open emergencies
  - unresolved discrepancies
- **Map:** OpenStreetMap through Leaflet 1.9.4, vendored in `wwwroot/lib/leaflet`. Each bus with a trusted position
  is drawn as a marker coloured green (live), amber (stale) or red (open emergency). Only good GPS fixes are drawn.
- **Table:** one row per bus in service, plus any bus that still has an open trip even if taken out of service.
  Columns: driver and phone, route, trip (direction, state, start, waiting-for-face and refused scans), on board out
  of assigned, GPS status, last position with age and speed, suspicious-fix count.
- **Tile source:** the `Map:TileUrl` setting on AdminWeb, defaulting to the public OpenStreetMap servers. Use your
  own or a commercial OpenStreetMap tile provider for heavy use.

## 5e. Driver profile

Driver app → **Profile** in the menu (or the driver's name at the foot of the sidebar on a computer). It shows:

- name, employee ID and photo (initials when there is none)
- assigned bus, registration and route, or "No bus assigned"
- phone, email and address
- driving licence number, category and expiry. The expiry is marked **Expired** once it has passed, and
  **Expires soon** from 30 days before.
- joining date and emergency contact
- *Change password* (current password, then a new one with 8+ characters, an uppercase letter and a digit)
- *Sign out*

Nothing on this screen can be edited. The school office keeps the record in admin web (Transportation → the
driver). If the API is older than the profile endpoint, the screen still shows the name and employee ID, says the
other details could not be loaded, and offers *Try again*.

## 5f. Navigation and screen sizes

After sign-in the app has four sections: **Home** (trip controls, counts, GPS), **Students** (the bus roster with
search and All / On bus / Not boarded / Stop issue filters), **Verify** (card and guardian face; without an active
trip it says why and links back to Home) and **Profile**.

| Screen | Menu | Layout |
|---|---|---|
| Phone, upright (below 600 px) | bottom bar | one column |
| Tablet, upright (600–1023 px) | side rail with labels | one wider column |
| Phone held sideways (700 px+ wide, under 500 px tall) | side rail | two columns, shorter top bar |
| Tablet sideways, laptop, desktop (1024 px+) | sidebar with the driver's name | two columns |

Two columns: Home (trip, actions, counts, GPS | students), Verify (steps, stop, student | card or face step),
Emergency (call 112 | report), Profile (identity, security | record). The red **SOS** button is in the top bar of
every section except Home, which has its own large SOS button. Emergency always opens as a separate page, so a stray
tap sends nothing.

## 6. Offline

The server accepts `offline: true` scans with the phone's capture time (`clientRecordedAt`). It allows ±2 minutes
against server time and the trip start, refuses a scan older than the student's latest checkpoint, and also records
the server-received time. **Home pickup and drop-off are never accepted offline** (`OFFLINE_NOT_ALLOWED`), because
the face check runs on the server. **Phone-side offline queue:** at a **school stop**, a card scan that cannot reach the server is saved on the phone
(Keystore/Keychain-backed storage, kept across restarts) with its `scanId` and the tap time, and the driver sees
*Saved on this phone. Not recorded yet.* At a home stop the app shows an error instead: the face check needs the
server. Saved scans are sent with `offline: true` every 30 seconds while any wait, or with *Send now* on Home under
**Saved scans**, which lists each as *Pending sync*, *Synced* or *Failed* (with the server's reason; *Dismiss*
clears it). A scan stays pending only while the server cannot be reached (no connection, timeout, 5xx); any other
answer settles it. *End trip* sends waiting scans first and warns if some are still unsent, because the server
refuses scans for an ended trip and those students would be reported as still on board. Synced scans are shown until
the next day.

## 7. API

All driver endpoints require role `Driver` (`DriverOnly`). Another driver's trip or handover returns 404.

| Method | Path | Purpose |
|---|---|---|
| POST | `/api/driver/auth/activate` | employee code + activation code + new password → token + device secret (once) |
| POST | `/api/driver/auth/login` | employee code + password + device secret → token |
| POST | `/api/driver/auth/change-password` | |
| GET | `/api/driver/me` | driver, buses (route, ordered stops with kind, roster with stop issues), open trip |
| GET | `/api/driver/profile` | the driver's own record, read-only (contact, address, licence, joining date, emergency contact, `hasPhoto`, buses); no sign-in data |
| GET | `/api/driver/profile/photo` | the driver's own photo, or 404 when there is none |
| POST | `/api/driver/trips` | `{direction: ToSchool\|FromSchool, busId?}` |
| GET | `/api/driver/trips/{id}` | |
| POST | `/api/driver/trips/{id}/pause` · `/resume` · `/end` | |
| GET | `/api/driver/trips/{id}/handovers` | every attempt on the trip |
| POST | `/api/driver/trips/{id}/scans` | `{cardUid, stopId, scanId, clientRecordedAt?, offline?}` → handover |
| GET | `/api/driver/handovers/{id}` | |
| POST | `/api/driver/handovers/{id}/challenge` | fresh head-turn challenge |
| POST | `/api/driver/handovers/{id}/live-verify` | `{challengeToken, frames[{imageBase64,tMs}]}` → `{handover, face}` |
| POST | `/api/driver/trips/{id}/locations` | `{points[{recordedAt, latitude, longitude, accuracy?, speed?, heading?, isMocked?}]}` (1-100) |
| GET | `/api/driver/trips/{id}/location` | current GPS status and last good fix |
| POST | `/api/driver/emergencies` | `{clientReportId, type, description?, latitude?, longitude?, accuracy?, locationRecordedAt?, reportedAt?, busId?}` |
| GET | `/api/driver/emergencies/{id}` | status of the driver's own report |

Admin endpoints (`AdminOnly`) under `/api/transport-ops`:

- `drivers/{id}/access`, `drivers/{id}/login {enabled}`, `drivers/{id}/activation-code`, `drivers/{id}/devices`,
  `drivers/{id}/devices/{deviceId}/revoke`
- `trips?date=`, `trips/{id}`, `discrepancies`, `discrepancies/{id}/resolve`
- `stop-issues`

Route stops have an additive `kind` (`Regular` | `School`) on the existing transportation endpoints.

## 8. Admin web

- **Transportation → route → stop → Stop type**: mark the school stop (RFID-only).
- **Bus Trips**: trips per day, every scan and its result, discrepancies to resolve.
- **Bus Trips → Stop issues**: students whose pickup or drop-off stop is missing, inactive, on another route or a
  school stop. Fix these before trips run. Otherwise the driver is refused at the door with that same reason.
- **Transportation → driver → Driver app**: activation code, sign-in switch, phones and revoke.

## 9. Building the app

Requirements: the Dart SDK range in `apps/driver_app/pubspec.yaml` (built and tested with Flutter 3.47.2).

```
cd apps/driver_app
flutter pub get
flutter analyze && flutter test
# Android (minSdk 23)
flutter build apk --release --dart-define=API_BASE_URL=https://api.your-school.example
# iOS (on a Mac with Xcode)
flutter build ipa --dart-define=API_BASE_URL=https://api.your-school.example
```

- Identity: Android `in.childguard.driver`, iOS `in.childguard.driver`, name "ChildGuard Driver". It is separate from
  the guardian app.
- Android permissions: INTERNET, CAMERA, NFC, fine/coarse/background location, foreground service (location), notifications.
  NFC, camera and GPS hardware are marked not required. On Android 10+ the driver must choose "Allow all the time"
  in the settings for screen-off tracking; the app says so and opens the settings.
- iOS: location usage strings and `UIBackgroundModes: location` are set.
- iOS: `NSCameraUsageDescription`, `NFCReaderUsageDescription`, ISO 7816 select identifiers, and the
  `Runner.entitlements` NFC Tag Reading capability. The Apple developer account must have *NFC Tag Reading* enabled
  for the bundle id. iOS cannot be built on Windows.
- Release signing (keystore / provisioning profile) is not in the repository. Add it as part of the school's own
  release setup.
- Without `API_BASE_URL`, the Android emulator uses `http://10.0.2.2:5275` and other targets use `localhost:5275`.

## 9a. Web version

`https://ruudylinux.github.io/Smart-Child-Safety-Management-system/driver/` is the same Flutter app built for the
browser. GitHub Pages publishes it with the guardian web app (workflow *Guardian web (GitHub Pages)*); it uses the
same Render API and Neon database.

What the browser can do:

- sign-in
- trips
- USB reader (keyboard mode)
- guardian face check with the browser camera
- emergency report

What it cannot do:

- **Phone NFC:** not offered.
- **GPS with the screen off or the tab in the background:** not possible. The bus position is sent only while the
  page is open and visible, so parents' live tracking stops whenever the page is hidden.
- **Device secret storage:** kept in the browser's storage, which is weaker than the phone keystore.

Use the Android app for real trips; the web version is for checking and demos. Camera, location and "Call 112" need
the browser's permission prompts.

## 10. Not built yet

These are later phases. The app labels them as unavailable and never fakes them:

- trip reports
- Bluetooth and serial-mode reader adapters and DESFire authentication, which need the actual reader model and its SDK
