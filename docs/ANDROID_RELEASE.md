# Android apps: release and push notifications

The driver app and the guardian app are published as signed APK files on GitHub Releases. Drivers and guardians
download them on the phone and install them. No store account is needed. iPhone apps need a Mac and an Apple
developer account, so they are not built here.

| App | Package | Install file |
|---|---|---|
| Driver | `in.childguard.driver` | `childguard-driver-<version>.apk` |
| Guardian | `com.childguard.guardian_app` | `childguard-guardian-<version>.apk` |

## Publish a new version
GitHub → Actions → **Android apps (GitHub Release)** → *Run workflow* → enter a version such as `1.0.1`. The workflow
tests both apps, builds signed APKs against `vars.API_BASE_URL`, creates tag `v1.0.1` and a release with both APKs
and `SHA256SUMS.txt`. Use a higher version every time; Android installs it over the old app and keeps the sign-in.

Share the release page link (`https://github.com/<owner>/<repo>/releases/latest`) with drivers and guardians.

## Installing on a phone
1. Open the release link on the phone and tap the APK for your role.
2. When Android asks, allow **Install unknown apps** for the browser (or Files app).
3. Open the app. Drivers activate with the code from the school office; guardians sign in with their contact number.

Play Protect may warn about an app from outside the Play Store; choose *Install anyway*. The same signing key can be
used later for a Play Store listing.

## Signing key
- One key signs both apps: `%USERPROFILE%\ChildGuardSigning\childguard-release.jks`, alias `childguard`. The password
  is in `README-KEEP-PRIVATE.txt` in the same folder.
- **Back the folder up** (USB drive or password manager). Without the key, installed apps can no longer be updated:
  every phone would have to uninstall and reinstall.
- CI reads it from the repository secrets `ANDROID_KEYSTORE_BASE64` and `ANDROID_KEYSTORE_PASSWORD`.
- Local release builds read `android/key.properties` in each app (git-ignored). Without that file, release builds
  are signed with the debug key and cannot update a published app.

## Push notifications (Firebase)
Push needs a Firebase project under the school's Google account. Until it is set up, guardians still see every alert
inside the app; only the phone notification is missing.

1. <https://console.firebase.google.com> → **Add project** (name it e.g. `childguard`). Google Analytics is not needed.
2. In the project: **Add app** → Android → package name `com.childguard.guardian_app` → *Register app* →
   **download `google-services.json`**. Skip the remaining SDK steps (the code is already in the app).
3. GitHub → repository → Settings → Secrets and variables → Actions → **New repository secret**:
   name `GOOGLE_SERVICES_JSON`, value: the whole content of `google-services.json`.
4. Firebase → Project settings (gear) → **Service accounts** → *Generate new private key* → a JSON file downloads.
   This file is a password: never commit it or send it by chat or email.
5. Render → `childguard-api` → **Environment** → *Secret Files* → add file name `firebase-service-account.json` with
   that JSON as content. Then add the environment variable `Firebase__CredentialsPath` =
   `/etc/secrets/firebase-service-account.json` and *Save, rebuild and deploy*.
6. Run the Android release workflow with a new version. The release notes say `Push notifications: on`.
7. Guardians install the new guardian APK and allow notifications when asked.

Check: after a guardian signs in on the new app, the API log shows no "has no registered device token" message for
them, and a test alert (for example a check-in) arrives as a phone notification.

Turning push off again: remove `Firebase__CredentialsPath` on Render and redeploy. The API then logs notifications
instead of sending them.
