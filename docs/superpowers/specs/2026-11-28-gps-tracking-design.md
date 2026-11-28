# GPS tracking (phase 2) — design

Status: approved by the project owner on 2026-11-28 (chat). Map tiles for the next phase: OpenStreetMap via `flutter_map`.

## Intent
The bus's real position, recorded by the driver app during an open trip (also in the background), stored and
checked by the server, so the school (now) and parents (next phase) see where the bus is and whether the data can be
trusted. Never simulated coordinates.

## Backend
- `BusLocationPoint` (append-only): `BusTripId`, `BusId`, `RecordedAt` (device), `ReceivedAt` (server), `Latitude`,
  `Longitude`, `AccuracyMeters?`, `SpeedMps?`, `HeadingDegrees?`, `Flag` (`Ok`=1, `LowAccuracy`=2, `Suspicious`=3).
  Unique (`BusTripId`, `RecordedAt`): a resend never duplicates. RESTRICT FKs.
- `RouteStop.Latitude/Longitude` (nullable, additive on stop DTO/request, admin route page).
- `POST /api/driver/trips/{id}/locations` `{points:[{recordedAt, latitude, longitude, accuracy?, speed?, heading?}]}`
  (1–100). Own trip only; trip Active or Paused. Response: accepted, duplicates, refused (index + reason), flagged.
- Rules (`Location` options): refused when lat/lon out of range, `RecordedAt` > now + 2 min or < trip start − 2 min;
  `LowAccuracy` when accuracy > 100 m; `Suspicious` when implied speed from the previous good point > 150 km/h.
  Only `Ok` points are the current position. Status: `Ended` (trip completed), `NoData`, `Stale` (last good point
  older than 120 s), `Live`.
- Admin: `GET /api/transport-ops/trips/{id}/location`; Bus Trips list and trip page show status, last position and age,
  suspicious / low-accuracy counts.

## Driver app
- `LocationSource` abstraction; `GeolocatorLocationSource` (Android foreground service + notification "Trip in
  progress — sharing bus location"; iOS background location mode, permission upgraded to Always).
- `LocationTracker`: sample every 10 s or 25 m; in-memory buffer; upload every 30 s and on trip end; keeps original
  timestamps; retries on failure; status Off / PermissionNeeded / Acquiring / Live / Stale / UploadFailing (+ waiting).
  Starts with an open Active/Paused trip, stops when it ends. Persisting the buffer is the offline-sync phase.

## Non-goals
Parent map, ETA, geofence stop events, notifications (next phase); fleet dashboard; persistent offline queue.
