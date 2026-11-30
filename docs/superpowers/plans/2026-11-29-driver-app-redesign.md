# Driver App Redesign, Driver Profile and Parent Photo Lock — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give the driver app the guardian app's look, add a read-only driver profile, and stop parents changing
their own profile photo or face photos.

**Architecture:** Copy the guardian design tokens and components into `apps/driver_app` and rebuild each screen on
them, with no change to state or controllers. Two read-only driver endpoints feed a new profile screen. The parent
photo lock is enforced on the API (403 on six guardian routes); the guardian app drops the matching controls.

**Tech Stack:** .NET 10 (ASP.NET Core, EF Core 9, xUnit), Flutter 3.47 (Material 3, provider), Playwright E2E.

**Spec:** `docs/superpowers/specs/2026-11-29-driver-app-redesign-design.md`

## Global Constraints

- No change to trip, scan, face verification, GPS or emergency behaviour (`AppState`, `VerifyController`,
  `EmergencyController`, `LocationTracker` untouched except where a task says so).
- DTO changes additive only. `DriverHomeDto` unchanged.
- No new packages in either Flutter app. No database migration.
- No change to admin web. Guardian app changes only for the photo lock (Task 6).
- Drivers cannot edit any profile detail. Parents cannot change profile photo or face photos; nothing stored is deleted.
- Kept widget keys: `open-emergency`, `call-112`, `send-emergency`, `kind-<apiName>`, `emergency-sent`, `gps-card`.
  Kept texts: `Student RFID`, `Guardian face`, `Authorization`, `DEVELOPMENT READER`, `Use this UID`,
  `Scan guardian face`, `Not authorised`, `Scan student card`, `Waiting for the card…`,
  `If anyone is in danger, call 112 now.`, `Send now`, `Cancel`, `NOT SENT YET`.
- Driver filled buttons min height 52, outlined 48.
- Refusal message for the parent lock, exact: `Photos and face photos are managed by the school office. Please ask
  the school office to update them.`
- Commit trailer: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. Driver with no bus assigned opens the profile → profile still loads (name, ID, contact), bus section says
   "No bus assigned". Test in Task 1 and Task 4.
2. Server without `/api/driver/profile` (old deploy, 404) → profile screen shows header from `AppState` and a
   "could not be loaded" alert, no crash. Test in Task 4.
3. Licence expiry: expired, within 30 days, null → badge "Expired" / "Expires soon" / none. Test in Task 4.
4. Narrow phone (360 px) dashboard and verify screens → no overflow errors in widget tests. Test in Task 3.
5. Older guardian app build calling `POST /api/me/photo` → gets 403 with the exact message (the app shows
   `e.message`). Test in Task 5.

---

### Task 1: Driver profile API

**Files:**
- Create: `src/ChildGuard.Application/DTOs/DriverProfileDtos.cs`
- Create: `src/ChildGuard.Application/Services/DriverProfileService.cs`
- Modify: `src/ChildGuard.Application/Interfaces/IDriverAccess.cs` (add `HasPhotoAsync` to `IDriverAccessRepository`;
  add `IDriverProfileService`)
- Modify: `src/ChildGuard.Infrastructure/Repositories/DriverAccessRepository.cs`
- Modify: `src/ChildGuard.Infrastructure/DependencyInjection.cs:54-58` (register `IDriverProfileService`)
- Modify: `src/ChildGuard.Api/Controllers/DriverController.cs` (two actions)
- Modify: `tests/ChildGuard.Application.Tests/Fakes/DriverFakes.cs` (implement `HasPhotoAsync`)
- Test: `tests/ChildGuard.Api.IntegrationTests/DriverProfileApiTests.cs`

**Interfaces:**
- Produces:
  - `record DriverProfileAddressDto(string? Line1, string? Line2, string? Locality, string? Landmark, string? City, string? District, string? State, string? PostalCode, string? Country)`
  - `record DriverProfileBusDto(int BusId, string BusNumber, string? RegistrationNumber, string? RouteName)`
  - `record DriverProfileDto(int DriverId, string FullName, string? EmployeeCode, string? Phone, string? Email, DriverProfileAddressDto? Address, string? LicenseNumber, string? LicenseCategory, DateOnly? LicenseExpiresOn, DateOnly? JoinedOn, string? EmergencyContactName, string? EmergencyContactPhone, bool HasPhoto, List<DriverProfileBusDto> Buses)`
  - `IDriverProfileService.GetAsync(int driverId, CancellationToken ct) -> Task<Result<DriverProfileDto>>`, failure text `"Driver not found."`
  - `IDriverAccessRepository.HasPhotoAsync(int driverId, CancellationToken ct) -> Task<bool>` (`_db.DriverPhotos.AnyAsync(p => p.DriverId == driverId)`)
  - `GET /api/driver/profile` → 200 `DriverProfileDto`; `GET /api/driver/profile/photo` → image or 404. Both on
    `DriverController` (class-level `DriverOnly`), id from `this.GetUserId()`.

- [ ] **Step 1: Write failing integration tests** in `DriverProfileApiTests : IClassFixture<DriverVerificationFactory>`.
  Copy the `ArrangeAsync`/`SignInDriverAsync` pattern from `DriverTripApiTests.cs:41-77`; set `Phone = "9000000001"`,
  `LicenseNumber = "GJ01-2020"`, `LicenseExpiresOn = new DateOnly(2027, 1, 31)` on the driver.
  - `Profile_ReturnsOwnRecordAndBus`: `FullName`, `EmployeeCode`, `Phone`, `LicenseNumber`, `LicenseExpiresOn` equal
    the seeded values; `Buses` has one entry with the seeded `BusNumber`; `HasPhoto` false.
  - `Profile_JsonHasNoSecrets`: raw JSON does not contain `passwordHash`, `failedLoginCount`, `lockedUntil`, `devices`.
  - `Profile_WithoutBus_StillLoads`: driver with no bus → 200, `Buses` empty.
  - `ProfilePhoto_404WhenNone_ImageWhenSet`: 404 first; then admin `POST /api/transportation/drivers/{id}/photo`
    (reuse the upload helper in `PhotoUploadLimitTests.cs`) → driver GET returns 200 with `image/` content type.
  - `Profile_OtherRolesRefused`: admin client and guardian client get 401 or 403 on both routes.
- [ ] **Step 2: Run** `dotnet test tests/ChildGuard.Api.IntegrationTests --filter DriverProfileApiTests` → FAIL (404).
- [ ] **Step 3: Implement** DTOs, repository method, `DriverProfileService` (reads `GetDriverAsync`,
  `ITripRepository.GetDriverBusesAsync`, `HasPhotoAsync`; buses ordered by `BusNumber`), fake, DI, controller actions.
  Photo action mirrors `DriverPhotosController.Get` (`Cache-Control: private, max-age=60`) via
  `IPhotoService.GetDriverPhotoAsync(this.GetUserId())`.
- [ ] **Step 4: Run** the filter again → PASS. Run `dotnet build ChildGuard.slnx -v q` and
  `dotnet test tests/ChildGuard.Application.Tests` → PASS.
- [ ] **Step 5: Commit** `feat(driver-api): read-only driver profile and own photo`.

### Task 2: Driver app design system

**Files:**
- Modify: `apps/driver_app/lib/core/theme.dart` (replace with guardian tokens)
- Modify: `apps/driver_app/lib/widgets/ui.dart` (keep `formatTime`, `StatusBanner`, `StatusChip.trip`,
  `SectionTitle`, `CountTile` signatures; restyle on new tokens)
- Create: `apps/driver_app/lib/widgets/cg.dart`
- Test: `apps/driver_app/test/design_system_test.dart`

**Interfaces:**
- Produces (copied from `guardian_app/lib/core/theme.dart` and `guardian_app/lib/widgets/cg_ui.dart`,
  `cg_glass.dart`, same names): `CgColors`, `CgSpace`, `CgRadius`, `CgText`, `CgShadows`, `CgMotion`,
  `CgPageTransitionsBuilder`, `buildTheme()` (body = guardian `buildCgTheme()` with filled min height 52, outlined 48),
  `CgBadge`, `CgTone`, `CgToneColors`, `CgGlass`, `CgCard`, `CgKpi`, `CgKpiGrid`, `CgAlert`, `CgRow`, `CgDefList`,
  `CgIconTile`, `CgBrandMark`, `CgBrandLockup({caption})`, `CgStatusPill`, `CgFadeIn`, and a new
  `CgAvatar({required String name, String? photoUrl, Map<String,String>? headers, double size = 40})` (initials
  fallback, `Image.network` with `errorBuilder` → initials).
- Old `CgColors` names used by driver screens (`danger`, `dangerSoft`, `surface`, `infoSoft`, `info`) stay as aliases
  until Task 3 replaces them, so every task compiles.
- Omit guardian-only parts: `CgSafety`, `CgPickupStateBadge`, `CgAsync`, `CgTimeline`, `CgSegment`.

- [ ] **Step 1: Write failing tests:** `CgAvatar` with no photo shows `RS` for `Ravi Shah`; `buildTheme()` filled
  button `minimumSize` height is 52; `CgBadge.warning('x')` renders text `x` and an icon when given one.
- [ ] **Step 2: Run** `cd apps/driver_app && flutter test test/design_system_test.dart` → FAIL.
- [ ] **Step 3: Implement** the files above.
- [ ] **Step 4: Run** `flutter analyze && flutter test` → no issues, all PASS (old screens still build).
- [ ] **Step 5: Commit** `feat(driver-app): guardian design system`.

### Task 3: Redesigned screens

**Files:**
- Modify: `apps/driver_app/lib/features/auth/sign_in_screen.dart`
- Modify: `apps/driver_app/lib/features/home/home_screen.dart`, `gps_card.dart`
- Modify: `apps/driver_app/lib/features/verify/verify_screen.dart`
- Modify: `apps/driver_app/lib/features/emergency/emergency_screen.dart`
- Modify: `apps/driver_app/lib/main.dart` (loading screen: `CgBrandMark` + spinner)
- Test: `apps/driver_app/test/home_screen_test.dart`; existing `verify_screen_test.dart`, `emergency_screen_test.dart`
  must pass unchanged.

**Interfaces:**
- Consumes: Task 2 components.
- Produces: `HomeScreen` avatar button with `Key('open-profile')` and tooltip `My profile` that pushes
  `ProfileScreen()` (Task 4 creates it; until then push a placeholder `Scaffold`). Verify button `Key('open-verify')`.

Layout (from spec): dashboard = brand header (lockup caption `Driver`, refresh, avatar) → greeting
`Good morning|afternoon|evening, <first name>` + `<EEEE, d MMMM> · Bus <n>` → trip card (`CgStatusPill`, direction,
route, start time, existing Start/Pause/Resume/End buttons and dialogs unchanged) → full-width `Verify student`
(only when trip Active; replaces the FAB) → full-width red `Emergency / SOS` (`open-emergency`, whenever a bus is
assigned) → `CgKpiGrid` with the four counts (same arithmetic as `_Counts`) → `GpsCard` on `CgCard` → `CgCard`
"Students (n)" of `CgRow`s with `CgBadge` status (stop issue in error tone). Sign-in uses the guardian
`CgAuthLayout` pattern (brand panel ≥ 960 px, caption `Driver app`), same fields, validators and texts. Verify and
emergency keep their stage logic; only widgets change (stage tracker on `CgGlass`, result card with 56 px icon,
emergency kinds as `ChoiceChip`s styled as large tiles, same keys).

- [ ] **Step 1: Write failing tests** in `home_screen_test.dart` (build `HomeScreen` with an `AppState` whose
  `FakeDriverApi.me()` returns one bus, two students, an Active trip; add a scriptable `meAnswer` to the fake):
  - finds `open-verify` and `open-emergency`; no `FloatingActionButton`.
  - with `TripState.paused`, `open-verify` is absent.
  - at `tester.view.physicalSize = Size(360, 800)` / `devicePixelRatio = 1`: no exceptions (`tester.takeException()`
    is null) on home and on `VerifyScreen`.
  - tapping `open-profile` pushes a new route.
- [ ] **Step 2: Run** `flutter test test/home_screen_test.dart` → FAIL.
- [ ] **Step 3: Implement** the screens. Remove the old `CgColors` aliases from Task 2 once nothing uses them.
- [ ] **Step 4: Run** `flutter analyze && flutter test` → PASS, including the unchanged verify and emergency tests.
- [ ] **Step 5: Commit** `feat(driver-app): redesigned sign-in, dashboard, verify and emergency`.

### Task 4: Driver profile screen

**Files:**
- Modify: `apps/driver_app/lib/data/models.dart` (add `DriverProfile`, `DriverProfileBus`)
- Modify: `apps/driver_app/lib/data/driver_api.dart` (add `profile()`, `changePassword()`, `profilePhotoUrl`)
- Modify: `apps/driver_app/lib/core/api_client.dart` only if it lacks an absolute-URL helper and auth headers getter
- Create: `apps/driver_app/lib/features/profile/profile_screen.dart`, `change_password_screen.dart`
- Modify: `apps/driver_app/lib/features/home/home_screen.dart` (push real `ProfileScreen`; drop popup Sign out menu)
- Modify: `apps/driver_app/test/fake_api.dart`
- Test: `apps/driver_app/test/profile_screen_test.dart`

**Interfaces:**
- Consumes: `GET /api/driver/profile`, `GET /api/driver/profile/photo`, `POST /api/driver/auth/change-password`
  `{currentPassword, newPassword}` → 204 / 400 `{message}`.
- Produces: `DriverApi.profile() -> Future<DriverProfile>`; `DriverApi.changePassword(String current, String next) -> Future<void>`;
  `DriverProfile.fromJson` (lenient like other models; `licenseExpiresOn` parsed as date-only);
  `String licenceState(DateTime? expires, DateTime today) -> 'expired' | 'soon' | 'ok' | 'none'` (soon = ≤ 30 days).

Screen: header `CgAvatar` (photo when `hasPhoto`, else initials) + name + `ID <employeeCode>`; cards Bus, Contact
(phone, email, address joined with ", "), Licence (number, category, expiry + badge `Expired` error / `Expires soon`
warning), Work (joined, emergency contact); note `Details are managed by the school office.`; `Change password`
row; red outlined `Sign out` (calls `AppState.signOut`, then `Navigator.popUntil(first)`). No edit controls anywhere.
Change password form reuses `SignInScreen._passwordRule` rules (move it to a shared top-level `passwordRule`).

- [ ] **Step 1: Write failing tests:**
  - loaded profile shows name, `ID DRV-014`, `Bus 12`, licence number; finds no `TextField` and no `Icons.edit*`.
  - `licenceState` table: yesterday → expired, today+30 → soon, today+31 → ok, null → none.
  - `profile()` throws `ApiException('Not found', 404)` → shows driver name from `AppState.driverName` and text
    containing `could not be loaded`.
  - no bus → `No bus assigned`.
  - change password: 400 with message `Current password is incorrect.` → message shown; success → snackbar
    `Password changed.` and route pops.
- [ ] **Step 2: Run** `flutter test test/profile_screen_test.dart` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `flutter analyze && flutter test` → PASS.
- [ ] **Step 5: Commit** `feat(driver-app): read-only driver profile`.

### Task 5: API — parents cannot change photos

**Files:**
- Modify: `src/ChildGuard.Api/Controllers/GuardianMeController.cs:199-205, 218-243, 261-277`
- Modify: `tests/ChildGuard.Api.IntegrationTests/FaceReferenceApiTests.cs:216-268` (rewrite the three guardian
  self-service tests)
- Modify: `tests/e2e/specs/pickup.spec.ts:11` (register the face through the admin route
  `/api/guardians/{guardianId}/face-registration` with an admin session; see `tests/e2e` helpers)
- Test: `tests/ChildGuard.Api.IntegrationTests/GuardianPhotoLockTests.cs`

**Interfaces:**
- Produces: `public const string OfficeManagesPhotos` on `GuardianMeController` with the exact Global Constraints
  message; the six actions `UploadMyPhoto`, `DeleteMyPhoto`, `RegisterFace`, `AnalyzeFaceImage`,
  `AddMyFaceReference`, `RemoveMyFaceReference` return `StatusCode(403, new { message = OfficeManagesPhotos })`
  before reading the body or calling any service. GET routes unchanged. Keep the action signatures (routes,
  rate-limit and size attributes) so Swagger and old clients see the same routes.

- [ ] **Step 1: Write failing tests** in `GuardianPhotoLockTests` (`_api.NewChildAsync(withFace: false)`,
  `_api.GuardianClient(...)`):
  - each of the six routes → 403 and JSON `message` equals the constant.
  - after the calls, DB has no `GuardianPhoto` and no active `GuardianFaceReferences` for that guardian.
  - a guardian with an existing photo (seeded via admin `POST /api/guardians/{id}/photo`) still gets 200 on
    `GET /api/me/photo`, and after `DELETE /api/me/photo` (403) the photo still exists.
  - admin `POST /api/guardians/{id}/face-references` still returns success.
  - Rewrite `FaceReferenceApiTests`: `AGuardian_ListsOnlyTheirOwnReferences` (references added through the admin
    route, guardian GET sees only own); `AGuardian_CannotRemoveReferences` (403, reference stays active); drop the
    guardian-analyze success assertion, keep the admin-forbidden one.
- [ ] **Step 2: Run** `dotnet test tests/ChildGuard.Api.IntegrationTests --filter "GuardianPhotoLockTests|FaceReferenceApiTests"` → FAIL.
- [ ] **Step 3: Implement.** Remove now-unused constructor dependencies only if nothing else in the controller uses them.
- [ ] **Step 4: Run** the full integration suite `dotnet test tests/ChildGuard.Api.IntegrationTests` → PASS (MySQL).
  Run the Playwright pickup spec per the `playwright-e2e` skill → PASS.
- [ ] **Step 5: Commit** `feat(api)!: only the school office changes guardian photos and face photos`.

### Task 6: Guardian app — remove photo and face controls

**Files:**
- Modify: `guardian_app/lib/screens/profile/profile_screen.dart` (remove `_changePhoto`, `_removePhoto`, camera
  badge, foot buttons, `_PhotoSourceSheet`; "Pickup verification" row becomes non-tappable with subtitle
  `Managed by the school office` when registered, `Ask the school office to register your face` when not)
- Modify: `guardian_app/lib/screens/home/home_tab.dart:82-93` (alert title `Face not registered`, message
  `Ask the school office to register your face before you collect a child.`, no action button)
- Modify: `guardian_app/lib/screens/pickup/pickup_verification_screen.dart:41` (same: no navigation)
- Delete: `guardian_app/lib/screens/face/face_registration_screen.dart`
- Modify: `guardian_app/lib/services/guardian_api_service.dart` (remove `uploadMyPhoto`, `deleteMyPhoto` and the
  face add/remove/analyze/register methods; keep reads)
- Test: `guardian_app/test/profile_lock_test.dart`

**Interfaces:**
- Consumes: Task 5 behaviour (older builds get the message).

- [ ] **Step 1: Write failing test:** build `ProfileScreen` with a fake `AuthProvider` profile
  (`faceRegistered: false`, `hasPhoto: true`, pattern from `app_flow_test.dart`): no text `Change photo`,
  `Remove photo`, `Add photo`, `Register your face`; finds `Ask the school office to register your face`.
- [ ] **Step 2: Run** `cd guardian_app && flutter test test/profile_lock_test.dart` → FAIL.
- [ ] **Step 3: Implement**; delete files and imports left unused (`image_picker` import in profile screen, models
  only the deleted screen used — keep any model a test still covers).
- [ ] **Step 4: Run** `flutter analyze && flutter test` → PASS.
- [ ] **Step 5: Commit** `feat(guardian-app): photos and face photos are managed by the school office`.

### Task 7: Docs and final verification

**Files:**
- Modify: `docs/DRIVER_APP.md` (section 7 API table: two profile rows; new section "Driver profile" after 5d: what
  it shows, read-only, office edits in admin web; section 4: guardian face photos are added by the office only)
- Modify: `docs/superpowers/specs/2026-11-29-driver-app-redesign-design.md` (status: approved)

- [ ] **Step 1:** Edit docs.
- [ ] **Step 2: Run** `dotnet build ChildGuard.slnx -v q`, `dotnet test tests/ChildGuard.Application.Tests`,
  `dotnet test tests/ChildGuard.Api.IntegrationTests`, the same on PostgreSQL if the local server is up
  (`CHILDGUARD_IT_PROVIDER=postgres`), `dotnet ef migrations has-pending-model-changes` for both providers (expect
  none), `flutter analyze && flutter test` in both apps → all PASS.
- [ ] **Step 3:** Run the driver web build (`flutter run -d chrome` in `apps/driver_app`) against local `start.bat`;
  screenshot sign-in, dashboard, verify, emergency, profile at 390 px and 1280 px. Check: no overflow, Emergency
  visible without scrolling on the dashboard at 390×844.
- [ ] **Step 4: Commit** `docs: driver profile and office-managed guardian photos` (include the spec and this plan).
