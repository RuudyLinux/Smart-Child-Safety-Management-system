# Project cleanup report

Date: 2026-11-29. Branch: `feat/driver-app-redesign`. Full audit: `PROJECT_STORAGE_AUDIT.md`.
Policy: remove only what is regenerated automatically or proven unused; no change to behaviour, business rules, UI,
database schema, migrations, package versions or git history.

This replaces the 2026-11-15 report. Still relevant from it: the backup branches `backup/before-project-cleanup` and
`backup/head-before-project-cleanup` exist locally, and its code-level findings (unused usings, CSS, packages) were
applied then.

## 1. Before and after

| Measure | Before | After |
|---|---:|---:|
| Project folder on disk (including `.git`) | 12.13 GB (11.30 GiB) | 3.42 GB (3.19 GiB) |
| Without rebuilt `bin/`, `obj/`, `.dart_tool/` | — | 3.06 GB (2.85 GiB) |
| Files (excluding `.git`) | 62,385 | 44,034 (mostly the Python environment) |
| Tracked files | 1,040 | 1,040 |
| Driver app direct packages | 10 | 9 |

**Storage recovered: 8.71 GB net (9.07 GB removed; validation then rebuilt 0.36 GB of `bin/`, `obj/` and
`.dart_tool/`, which development needs anyway).**

| Folder | Before | After |
|---|---:|---:|
| `guardian_app` | 3.6 GB | 81 MB |
| `apps/driver_app` | 3.3 GB | 175 MB |
| `face-service` | 2.8 GB | 2.89 GB (unchanged; `__pycache__` came back when the tests ran) |
| `src` | 1.2 GB | 165 MB |
| `tests` | 0.59 GB | 83 MB |
| `.git` | 23 MB | 23 MB |

## 2. What remains and why

| Resource | Size | Why it stays |
|---|---:|---|
| `face-service/.venv` | 2.70 GB | The face service's runtime. PyTorch 1.10 GB (anti-spoofing model) and TensorFlow 0.98 GB (DeepFace/ArcFace) are required; the running service, `start.bat` and the scheduled task use this environment. |
| `face-service/eval/datasets` | 179 MB | LFW evaluation dataset (protected; optional to delete, see section 8) |
| `.dart_tool/` (both apps) | 214 MB | Flutter package and analysis state, rebuilt by `flutter pub get` |
| `bin/`, `obj/` | 0.15 GB | .NET build output, rebuilt by `dotnet build` |
| API logs, last 7 days | 84 MB | Recent logs for debugging |
| `tests/e2e/node_modules` | 23 MB | Playwright |
| Source, docs, git | about 30 MB | The project |

## 3. Removed (all git-ignored; each path checked for tracked files first)

| Path | Size | Type |
|---|---:|---|
| `guardian_app/build` | 3,057 MB | Flutter build output |
| `apps/driver_app/build` | 3,029 MB | Flutter build output |
| `guardian_app/.dart_tool` | 561 MB | Flutter cache |
| `apps/driver_app/.dart_tool` | 298 MB | Flutter cache |
| `src/ChildGuard.Api/logs/childguard-api-*.log` dated 2026-09-08 to 2026-11-18 (29 files) | 1,036 MB | old development logs |
| `tests/ChildGuard.Api.IntegrationTests/bin`, `obj` | 473 MB | build output (included 300+ MB of test-run logs) |
| `bin/`, `obj/` of the 6 source projects and the unit-test project | 128 MB | build output |
| `tests/ChildGuard.AdminWeb.Tests` (`bin`, `obj`, then the empty folder) | 23 MB | build output of a test project that was never committed |
| `tests/e2e/.e2e`, `playwright-report`, `test-results` | 48 MB | E2E stack output |
| `.playwright-mcp` | 4 MB | old browser-tool screenshots and page dumps (2026-11-05 to 11-07) |
| `face-service/**/__pycache__` (outside `.venv`) | 0.2 MB | Python bytecode |

The build output that the validation runs produced afterwards (Flutter `build/` 1.1 GB, E2E output 48 MB) was removed
again the same way.

## 4. Dependencies and code

- **Removed:** `cupertino_icons` from `apps/driver_app/pubspec.yaml`. Not used anywhere. `pubspec.lock` lost only that
  entry; no other version changed.
- **Kept:** every other Flutter, NuGet and Python package (each one is imported or registered; details in the audit).
- **Code:** nothing removed. `dotnet format analyzers` (unused usings, private members, parameters, migrations excluded)
  and `flutter analyze` found no unused code.

## 5. Changes to stop logs filling the disk again

| File | Change |
|---|---|
| `src/ChildGuard.Api/Program.cs` | The rolling log file keeps 14 days instead of Serilog's default 31 (`retainedFileCountLimit: 14`). Only affects local runs; containers already set `LogToFile=false`. |
| `tests/ChildGuard.Api.IntegrationTests/Infrastructure/ApiFactory.cs` | `LogToFile=false` for the test API: no more 300 MB log file in the test `bin` per run. Console logging unchanged. The integration `bin` is now 40 MB after a run instead of 471 MB. |

`.gitignore` already covers every removed folder (checked by recreating each folder and running `git check-ignore`);
it was not changed.

## 6. Preserved

Source, migrations (MySQL and PostgreSQL), configuration, deployment files, Flutter platform folders, the face
service's environment and evaluation data, database backups (`backups/`), `.env.local`, git history, IDE settings,
and the uncommitted files `bulk-import-demo/`, `school_bus_routes_demo.json` and `.claude/`.

## 7. Verification after cleanup

| Check | Result |
|---|---|
| `dotnet build` (solution) | 0 errors, 4 warnings (EF1002 raw-SQL notes in `DatabaseMaintenanceService.cs` and `DriverTripsMigrationTests.cs`; present before the cleanup) |
| Unit tests | 564/564 |
| Integration tests, MySQL (real API, auth, authorization, RFID, bus trips, face checks with the stub, uploads) | 387/387 |
| Integration tests, PostgreSQL | 387/387 |
| Migration drift, MySQL and PostgreSQL | none (checked before the cleanup on the same model; no model or migration file changed) |
| Driver app: `pub get`, `analyze`, `test`, `build web --release`, `build apk --release` | clean, 74/74, OK, OK (52.4 MB APK; NFC, camera, GPS and URL-launcher plugins compiled) |
| Guardian app: `pub get`, `analyze`, `test`, `build web --release` | clean, 28/28, OK |
| Face service: `pip check`, unit tests, imports (DeepFace, torch, OpenCV, FastAPI), health of the running service | OK, 104/104, OK, `{"status":"ok"}` |
| Playwright E2E (setup + Chromium, isolated stack) | 152/153 in the full run; the failing test passes on its own (see section 8) |

The same suites were green on this branch before the cleanup: unit 564, integration 387 on both databases, driver
app 74, guardian app 28, Playwright pickup spec 18.

## 8. Open points

- **Flaky E2E test:** `dashboard.spec.ts` "a student without a card and without check-in raises alerts" failed once
  in the full run and passed when run on its own (8/8). Three workers share one database, and the dashboard alert list
  is capped, so other tests' students can push this test's row out of the list. No dashboard code changed. Fix later
  by making the test look for its row in a list that is not capped, or run that spec serially.
- **Log volume:** most API log lines are EF Core SQL at Information level. Adding a Serilog override such as
  `"Microsoft.EntityFrameworkCore.Database.Command": "Warning"` would cut local logs by roughly 90%. Not done here,
  because it changes what developers see in the logs.
- **Optional:** `face-service/eval/datasets/lfw_download/lfw.tgz` (172 MB) is needed only to measure recognition
  accuracy and can be downloaded again with `eval/prepare_lfw.py`. Left in place because datasets are protected.
- **Each Flutter Android build adds about 1 GB** of `build/` output per app. Run `flutter clean` in the app folder
  after release builds to reclaim it.
- **Kept on purpose (from 2026-11-15, still true):** `neon.ts` and the root `package.json` / `package-lock.json` (Neon
  CLI configuration); pinned EF Core 9.0.19 and MySqlConnector 2.6.2 references; the 4 build warnings above.
