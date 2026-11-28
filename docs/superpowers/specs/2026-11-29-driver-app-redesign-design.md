# Driver app redesign and driver profile

Date: 2026-11-29. Status: approved 2026-11-29.

## Intent

The driver app should look and feel like the guardian app and the admin web, so ChildGuard reads as one product.
Drivers also get a profile screen showing what the school holds about them.

## Goals

- Guardian app design system (colours, type scale, spacing, radius, cards, badges, KPI tiles, alerts) in the driver app.
- Every driver screen redesigned: sign-in, dashboard, verify student, emergency, GPS card, loading and error states.
- A new read-only driver profile screen with change password and sign out.

## Non-goals and anti-goals

- No change to trip, scan, face verification, GPS or emergency behaviour.
- No bottom navigation. Trip actions stay on one screen.
- Drivers cannot edit their record. The school office manages it.
- No change to the guardian app or admin web. No new packages. No database migration.
- Anti-goal: Verify student or Emergency becoming harder to reach or harder to read in daylight.

## Approaches

| Approach | Trade-off |
|---|---|
| A. Reskin only | Fastest, but still feels like a different app |
| **B. Guardian-style screens (chosen)** | Same look and components, flows unchanged, trip actions on one screen |
| C. B plus bottom tabs | Closest to the guardian app, but an extra tap at the bus door and more test changes |

## Design

### Shared look

Copy the guardian theme tokens and the needed components into `apps/driver_app`. A shared Flutter package was not
chosen because it would mean changing the guardian app. Buttons keep the driver app's current height (52 filled,
48 outlined) so they stay easy to tap.

### Screens

- **Dashboard:** brand header with refresh and the driver's avatar (opens the profile), greeting with date and bus,
  trip card (status, direction, route, start time, actions), Verify student and Emergency as large buttons, four KPI
  tiles (2 by 2 on phones, 4 across when wide), GPS card, student list in one card with status badges. Verify student
  moves from a floating button to a full-width button and still appears only during an active trip. Emergency stays
  visible whenever a bus is assigned, and stays high on the screen.
- **Sign-in:** brand mark and form card, with a brand side panel on wide screens (web).
- **Verify student:** restyled three-step tracker, student card, large success and refusal results.
- **Emergency:** Call 112 stays first; report types as large selectable tiles; clear sending, not sent and sent states.
- **Profile:** photo or initials, name, employee ID, assigned bus and route, phone, email, address, licence number,
  category and expiry (with a warning when expired or expiring within 30 days), joining date, emergency contact,
  change password, sign out.

### Profile data (additive API)

- `GET /api/driver/profile` (role `Driver`, own record only) returns the profile fields above. It does not return
  password, lockout or device data.
- `GET /api/driver/profile/photo` returns the driver's own photo, or 404 when none exists.
- Change password uses the existing `POST /api/driver/auth/change-password`.
- If the server does not yet have the profile endpoint, the screen still shows name, employee ID and bus, and says
  the other details could not be loaded.
- `DriverHomeDto` and other existing contracts stay unchanged.

### Compatibility and tests

- Existing widget-test keys and texts are kept (`call-112`, `send-emergency`, `kind-*`, `gps-card`,
  `open-emergency`, `Student RFID`, `Scan guardian face`, and the rest).
- New tests: profile screen (loaded, endpoint missing, password change), API integration tests for the two endpoints
  (own data only, other roles refused).
- Verify with `flutter analyze`, `flutter test`, the .NET unit and integration tests, and a look at the web build at
  phone and desktop widths.
- `docs/DRIVER_APP.md` gets the profile screen and the two endpoints.

## Parents cannot change their photos (approved business rule change, 2026-11-29)

Decision: parents change neither their profile photo nor their face photos. Only the school office does, in admin
web. Reason: nobody can swap the face that releases a child.

- The API refuses these guardian calls with 403 and a plain message telling the parent to ask the school office:
  `POST` and `DELETE /api/me/photo`, `POST /api/me/face-registration`,
  `POST /api/me/face-references/analyze`, `POST /api/me/face-references`,
  `DELETE /api/me/face-references/{id}`. Reading stays allowed.
- Admin endpoints and existing stored photos and face data are unchanged. Nothing is deleted.
- The guardian app removes the change, remove and register controls. It shows the photo and face registration status
  read-only, with "Ask the school office" where a face is not yet registered.
- Older guardian app builds keep working and show the refusal message.
- Not affected: the photo a parent supplies for a temporary pickup person. Parents already cannot change a child's
  photo.
- Consequence: a new parent must visit the office before a face check can pass at pickup or at the bus door.
- This overrides the "no change to the guardian app" non-goal above, for this rule only.

## Left to the builder

Exact component split, icons, wording of new empty and error states.
