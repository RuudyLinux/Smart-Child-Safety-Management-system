# ChildGuard Driver

Flutter app for school bus drivers: device-bound sign-in, trips, and the student handover
`STUDENT RFID -> GUARDIAN FACE -> AUTOMATIC AUTHORIZATION`. Every decision is made by ChildGuard.Api.

See [docs/DRIVER_APP.md](../../docs/DRIVER_APP.md) for the workflow, RFID hardware, API, builds and limits.

```
flutter pub get
flutter analyze && flutter test
flutter run --dart-define=API_BASE_URL=http://<api-host>:5275
```

Layout: `lib/core` (API client, secure session store, theme), `lib/data` (DTOs, driver API), `lib/rfid` (reader
abstraction, phone NFC, debug-only development reader), `lib/state` (sign-in and trip state),
`lib/features` (sign-in, dashboard, verification with the live face burst).
